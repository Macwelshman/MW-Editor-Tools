using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace MW.EditorTools.Modules.PackageAppend
{
    internal static class PackageValidation
    {
        private static readonly Regex Id = new Regex(@"\A[0-9a-fA-F]{32}\z");
        private static readonly Regex Tokens = new Regex(
            @"\$fstrref\s*:\s*""CID:(?<id>[0-9a-fA-F]{32})""|""assetdb://global/(?<id>[0-9a-fA-F]{32})""|""(?:\\.|[^""\\])*""");

        internal static IEnumerable<string> References(string text) => Tokens.Matches(text).Cast<Match>()
            .Where(token => token.Groups["id"].Success).Select(token => token.Groups["id"].Value);

        internal static IEnumerable<string> References(ZipArchive zip) => zip.Entries.Where(IsPrefab)
            .SelectMany(entry =>
            {
                using (var reader = new StreamReader(entry.Open())) return References(reader.ReadToEnd());
            });

        internal static Dictionary<string, ZipArchiveEntry> Index(ZipArchive zip)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in zip.Entries)
            {
                if (!paths.Add(entry.FullName))
                    throw new InvalidDataException("Duplicate package path: " + entry.FullName);
                if (!entry.FullName.EndsWith(".cid", StringComparison.OrdinalIgnoreCase)) continue;
                if (entry.Length != 32)
                    throw new InvalidDataException("Invalid CID sidecar: " + entry.FullName);
                using (var reader = new StreamReader(entry.Open()))
                {
                    var id = reader.ReadToEnd();
                    if (!Id.IsMatch(id) || zip.GetEntry(entry.FullName.Substring(0, entry.FullName.Length - 4)) == null)
                        throw new InvalidDataException("Invalid CID sidecar: " + entry.FullName);
                    if (ids.ContainsKey(id))
                        throw new InvalidDataException("Duplicate asset ID " + id + " in " + entry.FullName);
                    ids.Add(id, entry);
                }
            }
            return ids;
        }

        internal static IEnumerable<string> PrefabPaths(ZipArchive zip)
        {
            return zip.Entries.Where(entry => IsPrefab(entry))
                .Select(entry => Uri.UnescapeDataString(entry.FullName))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsPrefab(ZipArchiveEntry entry) =>
            entry.FullName.EndsWith(".Prefab", StringComparison.OrdinalIgnoreCase);

        internal static void Check(ZipArchive zip, Func<string, bool> externalExists)
        {
            var ids = Index(zip);
            var missing = new List<string>();
            foreach (var entry in zip.Entries)
            {
                if (!IsPrefab(entry)) continue;
                using (var reader = new StreamReader(entry.Open(), true))
                {
                    var text = reader.ReadToEnd().TrimStart();
                    if (!text.StartsWith("{", StringComparison.Ordinal))
                        throw new InvalidDataException("Cannot verify references in non-JSON prefab: " + entry.FullName);
                    foreach (var reference in References(text))
                    {
                        if (!ids.ContainsKey(reference) && !externalExists(reference))
                            missing.Add(entry.FullName + " → " + reference);
                        if (missing.Count == 12)
                            throw new InvalidDataException("Unresolved prefab references:\n" + string.Join("\n", missing));
                    }
                }
            }
            if (missing.Count != 0)
                throw new InvalidDataException("Unresolved prefab references:\n" + string.Join("\n", missing));
        }
    }
}
