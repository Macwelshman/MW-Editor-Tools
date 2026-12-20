using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using ZipOutputStream = ICSharpCode.SharpZipLib.Zip.ZipOutputStream;
using ZipEntry = ICSharpCode.SharpZipLib.Zip.ZipEntry;
using CompressionMethod = ICSharpCode.SharpZipLib.Zip.CompressionMethod;

namespace MW.EditorTools.Modules.PackageAppend
{
    // Stop and final publication compete for the same transition, including on worker threads.
    internal sealed class PackageOperation
    {
        private const int Running = 0, Cancelled = 1, Committing = 2;
        private int state;
        internal bool CanStop => Volatile.Read(ref state) == Running;
        internal bool Stopping => Volatile.Read(ref state) == Cancelled;
        internal bool Stop() => Interlocked.CompareExchange(ref state, Cancelled, Running) == Running;
        internal void Check()
        {
            if (Stopping) throw new OperationCanceledException();
        }
        internal void Commit()
        {
            if (Interlocked.CompareExchange(ref state, Committing, Running) != Running)
            {
                Check();
                throw new InvalidOperationException("The package is already being saved.");
            }
        }
    }

    internal static class PackageUpdate
    {
        internal static string Append(string target, Action<string> writeIncoming, Func<string, bool> externalExists,
            IEnumerable<string> mods, IEnumerable<string> dlcs, string backupDirectory = null, string destination = null,
            Action<string, double> progress = null, bool saveBackup = true, PackageOperation operation = null)
        {
            destination = destination ?? target;
            bool inPlace = string.Equals(target, destination, StringComparison.OrdinalIgnoreCase);
            string work = target + "." + Guid.NewGuid().ToString("N");
            string incoming = work + ".incoming";
            string staged = work + ".tmp";
            string backup = !saveBackup ? string.Empty : string.IsNullOrWhiteSpace(backupDirectory) ? work + ".backup.zip" :
                Path.Combine(Path.GetFullPath(backupDirectory.Trim()), Path.GetFileName(work) + ".backup.zip");
            try
            {
                progress?.Invoke("Staging selected assets and dependencies", 0.02);
                operation?.Check();
                writeIncoming(incoming);
                operation?.Check();
                progress?.Invoke("Comparing package entries and asset IDs", 0.20);
                byte[] originalHash;
                int added;
                using (var input = File.OpenRead(target))
                using (var existing = new ZipArchive(input, ZipArchiveMode.Read, true))
                using (var source = ZipFile.OpenRead(incoming))
                {
                    originalHash = Digest(input);
                    var entries = PackageValidation.Index(existing);
                    var additions = PackageValidation.Index(source);
                    var paths = new HashSet<string>(existing.Entries.Select(x => x.FullName), StringComparer.OrdinalIgnoreCase);
                    var append = new List<ZipArchiveEntry>();
                    foreach (var pair in additions)
                    {
                        operation?.Check();
                        var sidecar = pair.Value;
                        var name = sidecar.FullName.Substring(0, sidecar.FullName.Length - 4);
                        var payload = source.GetEntry(name);
                        if (entries.TryGetValue(pair.Key, out var previous))
                        {
                            var oldName = previous.FullName.Substring(0, previous.FullName.Length - 4);
                            if (oldName == name && SameContent(existing.GetEntry(oldName), payload)) continue;
                            throw new InvalidDataException("Duplicate asset ID " + pair.Key + " for " + oldName + " and " + name);
                        }
                        if (!paths.Add(name) || !paths.Add(sidecar.FullName))
                            throw new InvalidDataException("Package already contains " + name + " with a different ID.");
                        append.Add(payload);
                        append.Add(sidecar);
                    }

                    added = append.Count / 2;
                    if (added == 0 && inPlace) return null;
                    var dependencies = existing.GetEntry("package.deps");
                    if (dependencies == null)
                        throw new InvalidDataException("The target does not contain the native package.deps manifest.");
                    JObject manifest;
                    using (var reader = new StreamReader(dependencies.Open()))
                        manifest = JObject.Parse(reader.ReadToEnd());
                    Merge(manifest, "modDependencies", mods);
                    Merge(manifest, "dlcDependencies", dlcs);

                    WriteStored(staged, existing.Entries.Concat(append).ToArray(), dependencies, manifest, progress, operation);
                }
                progress?.Invoke("Checking asset references in the updated package", 0.68);
                using (var result = ZipFile.OpenRead(staged)) PackageValidation.Check(result, externalExists);
                using (var current = File.OpenRead(target))
                    if (!Digest(current).SequenceEqual(originalHash))
                        throw new IOException("The target package changed during validation. Retry with the current copy.");
                if (saveBackup)
                {
                    progress?.Invoke("Creating backup ZIP", 0.78);
                    WriteBackup(target, backup, originalHash, operation, value => progress?.Invoke("Creating backup ZIP", .78 + .09 * value));
                }
                progress?.Invoke("Saving the verified package", 0.88);
                operation?.Commit();
                if (inPlace) File.Replace(staged, target, null);
                else File.Move(staged, destination);
                // Null is a no-op; an empty path is a successful append without a backup.
                return backup;
            }
            finally
            {
                File.Delete(incoming);
                File.Delete(staged);
            }
        }

        internal static void StripExternal(string staged, PackageRules rules, PackageOperation operation = null, Action<string,double> progress = null)
        {
            var filtered = staged + ".filtered";
            using (var archive = ZipFile.OpenRead(staged))
            {
                var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var index = PackageValidation.Index(archive);
                var textures = TextureUsage.TextureIds(index).ToArray();
                if (textures.Length > 0)
                {
                    var usage = new TextureUsage(textures);
                    usage.ReadArchive(archive, index, rules.External, operation);
                    foreach (var id in textures) rules.ClassifyTexture(id, usage);
                }
                foreach (var pair in index)
                {
                    if (!rules.External.Contains(pair.Key)) continue;
                    var path = pair.Value.FullName;
                    removed.Add(path);
                    removed.Add(path.Substring(0, path.Length - 4));
                }
                var deps = archive.GetEntry("package.deps") ?? throw new InvalidDataException("Missing package manifest.");
                using (var reader = new StreamReader(deps.Open()))
                    WriteStored(filtered, archive.Entries.Where(e => !removed.Contains(e.FullName)).ToArray(),
                        deps, JObject.Parse(reader.ReadToEnd()), (label, value) => progress?.Invoke(label, (value - .25) / .4), operation);
            }
            File.Replace(filtered, staged, null);
        }

        private static void WriteStored(string staged, ZipArchiveEntry[] files, ZipArchiveEntry dependencies,
            JObject manifest, Action<string, double> progress, PackageOperation operation)
        {
            var manifestBytes = System.Text.Encoding.UTF8.GetBytes(manifest.ToString());
            using (var file = File.Open(staged, FileMode.CreateNew, FileAccess.ReadWrite))
            using (var result = new ZipOutputStream(file))
            {
                int completed = 0;
                var buffer = new byte[256 * 1024];
                long totalBytes = files.Sum(entry => entry == dependencies ? manifestBytes.Length : entry.Length);
                long written = 0;
                var reportEvery = Math.Max(buffer.Length, totalBytes / 100);
                long lastReport = 0;
                void ReportCopy()
                {
                    if (progress == null || written - lastReport < reportEvery) return;
                    lastReport = written;
                    progress($"Writing archive entries ({completed}/{files.Length})",
                        .25 + .4 * written / Math.Max(1, totalBytes));
                }
                progress?.Invoke("Writing archive entries", .25);
                foreach (var entry in files)
                {
                    // The game locates payloads by their raw ZIP offsets.
                    var output = new ZipEntry(entry.FullName)
                    {
                        CompressionMethod = CompressionMethod.Stored,
                        Size = entry == dependencies ? manifestBytes.Length : entry.Length,
                        DateTime = entry.LastWriteTime.DateTime,
                        IsUnicodeText = true
                    };
                    operation?.Check();
                    result.PutNextEntry(output);
                    if (entry == dependencies)
                    {
                        result.Write(manifestBytes, 0, manifestBytes.Length);
                        written += manifestBytes.Length;
                    }
                    else using (var from = entry.Open())
                    {
                        int read;
                        while ((read = from.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            operation?.Check();
                            result.Write(buffer, 0, read);
                            written += read;
                            ReportCopy();
                        }
                    }
                    result.CloseEntry();
                    completed++;
                    ReportCopy();
                }
                progress?.Invoke($"Writing archive entries ({completed}/{files.Length})", .65);
            }
        }

        internal static string Fingerprint(string path)
        {
            var cid = File.ReadAllText(path + ".cid");
            if (!System.Text.RegularExpressions.Regex.IsMatch(cid, @"\A[0-9a-fA-F]{32}\z"))
                throw new InvalidDataException("Cannot preserve an invalid package ID.");
            using (var file = File.OpenRead(path))
                return cid + ":" + Convert.ToBase64String(Digest(file));
        }

        internal static string ReplaceVerified(string target, string staged, string expected, PackageOperation operation = null, Action<string,double> progress = null)
        {
            operation?.Check();
            progress?.Invoke("Checking original package", 0);
            if (Fingerprint(target) != expected) throw new IOException("Package changed. Confirm overwrite again.");
            var backup = target + "." + Guid.NewGuid().ToString("N") + ".backup.zip";
            WriteBackup(target, backup, Convert.FromBase64String(expected.Substring(33)), operation,
                value => progress?.Invoke("Backing up original package", .1 + .65 * value));
            progress?.Invoke("Verifying backup ZIP", .8);
            using (var zip = ZipFile.OpenRead(backup))
            using (var file = zip.GetEntry(Path.GetFileName(target)).Open())
            using (var reader = new StreamReader(zip.GetEntry(Path.GetFileName(target) + ".cid").Open()))
            using (var sha = SHA256.Create())
                if (reader.ReadToEnd() + ":" + Convert.ToBase64String(sha.ComputeHash(file)) != expected)
                    throw new IOException("Backup verification failed.");
            if (Fingerprint(target) != expected) throw new IOException("Package changed during backup.");
            progress?.Invoke("Replacing verified package", 1);
            operation?.Commit();
            File.Replace(staged, target, null);
            return backup;
        }

        private static void WriteBackup(string target, string backup, byte[] originalHash, PackageOperation operation, Action<double> progress)
        {
            if (!Directory.Exists(Path.GetDirectoryName(backup)))
                throw new DirectoryNotFoundException("The backup folder does not exist.");
            var partial = backup + ".tmp";
            try
            {
                using (var input = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
                {
                    if (!Digest(input).SequenceEqual(originalHash))
                        throw new IOException("The source changed before the backup could be created.");
                    input.Position = 0;
                    long reported = 0;
                    using (var entry = zip.CreateEntry(Path.GetFileName(target)).Open())
                    {
                        var buffer = new byte[256 * 1024];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            operation?.Check();
                            entry.Write(buffer, 0, read);
                            if (input.Position - reported >= Math.Max(buffer.Length, input.Length / 50))
                            {
                                reported = input.Position;
                                progress((double)reported / input.Length);
                            }
                        }
                    }
                    var sidecar = target + ".cid";
                    if (File.Exists(sidecar)) zip.CreateEntryFromFile(sidecar, Path.GetFileName(sidecar));
                }
                File.Move(partial, backup);
            }
            finally { File.Delete(partial); }
        }

        private static void Merge(JObject manifest, string field, IEnumerable<string> added)
        {
            var existing = manifest[field] as JArray;
            if (existing == null && manifest[field] != null && manifest[field].Type != JTokenType.Null)
                throw new InvalidDataException("Invalid package manifest field: " + field);
            manifest[field] = new JArray((existing?.Values<string>() ?? Enumerable.Empty<string>())
                .Concat(added).Distinct(StringComparer.Ordinal));
        }

        private static byte[] Digest(Stream stream)
        {
            stream.Position = 0;
            using (var sha = SHA256.Create()) return sha.ComputeHash(stream);
        }

        private static bool SameContent(ZipArchiveEntry first, ZipArchiveEntry second)
        {
            if (first.Length != second.Length) return false;
            using (var a = first.Open())
            using (var b = second.Open())
            using (var sha = SHA256.Create()) return sha.ComputeHash(a).SequenceEqual(sha.ComputeHash(b));
        }
    }
}
