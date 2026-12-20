using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MW.EditorTools.Modules.PackageAppend
{
    // Preview only. Writes always validate the actual supplying archive again.
    internal sealed class PackageCatalog
    {
        private readonly Dictionary<string, (long length, long stamp, string[] ids)> cache =
            new Dictionary<string, (long, long, string[])>(StringComparer.OrdinalIgnoreCase);

        internal JArray Find(string folder, string target, HashSet<string> selected, HashSet<string> dependencies,
            JArray warnings, Action<int,int> report)
        {
            var found = new List<JObject>();
            var files = Directory.GetFiles(folder, "*.cok");
            for (int i = 0; i < files.Length; i++)
            {
                var path = files[i];
                report(i + 1, files.Length);
                if (string.Equals(path, target, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var info = new FileInfo(path);
                    if (!cache.TryGetValue(path, out var entry) || entry.length != info.Length ||
                        entry.stamp != info.LastWriteTimeUtc.Ticks)
                    {
                        using (var archive = ZipFile.OpenRead(path))
                        {
                            if (archive.GetEntry("package.deps") == null) continue;
                            entry = (info.Length, info.LastWriteTimeUtc.Ticks, PackageValidation.Index(archive).Keys.ToArray());
                            cache[path] = entry;
                        }
                    }
                    int count = entry.ids.Count(dependencies.Contains);
                    if (count != 0)
                        found.Add(new JObject { ["source"] = info.Name, ["count"] = count,
                            ["containsSelection"] = entry.ids.Any(selected.Contains) });
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
                {
                    warnings.Add("Could not scan " + Path.GetFileName(path) + ". " + ex.Message);
                }
            }
            return new JArray(found.OrderBy(x => (bool)x["containsSelection"]).ThenByDescending(x => (int)x["count"])
                .ThenBy(x => (string)x["source"], StringComparer.OrdinalIgnoreCase));
        }
    }
}

namespace MW.EditorTools.Modules.PackageAppend
{
    internal sealed class PublishedPackage
    {
        internal string Id, Name;
        internal string Key => "pdx:" + Id;
        internal readonly HashSet<string> Assets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Only read installed archives. Metadata supplies labels, never paths.
        internal static List<PublishedPackage> Discover(string mods, Action<string> warn)
        {
            var result = new List<PublishedPackage>();
            var root = Path.Combine(mods, "pdx_mods");
            if (!Directory.Exists(root)) return result;
            var names = new Dictionary<string,string>();
            var metadata = Path.Combine(mods, "pdx_mods_cache.json");
            try
            {
                if (File.Exists(metadata) && JObject.Parse(File.ReadAllText(metadata))["items"] is JArray items)
                {
                    foreach (var dep in items.SelectMany(i => i["dependencies"] as JArray ?? new JArray()))
                        if ((string)dep["type"] == "MOD" && dep["id"] != null)
                            names[(string)dep["id"]] = (string)dep["displayName"];
                    foreach (var item in items)
                        if ((string)item["source"] == "pdx_mods" && item["id"] != null)
                            names[(string)item["id"]] = (string)item["displayName"];
                }
            }
            catch (Exception e) { warn("Could not read published mod names. " + e.Message); }

            var folders = Directory.GetDirectories(root).Select(path => new { path, parts = Path.GetFileName(path).Split('_') })
                .Where(f => f.parts.Length == 2 && long.TryParse(f.parts[0], out var id) && id > 0 && id.ToString() == f.parts[0]
                    && int.TryParse(f.parts[1], out _)).GroupBy(f => f.parts[0]);
            foreach (var group in folders)
            {
                var folder = group.OrderByDescending(f => int.Parse(f.parts[1])).First().path;
                var package = new PublishedPackage { Id = group.Key };
                names.TryGetValue(group.Key, out package.Name);
                foreach (var file in Directory.GetFiles(folder, "*.cok"))
                {
                    try
                    {
                        using (var zip = ZipFile.OpenRead(file))
                        {
                            if (zip.GetEntry("package.deps") == null) continue;
                            var index = PackageValidation.Index(zip);
                            if (string.IsNullOrWhiteSpace(package.Name)) package.Name = Path.GetFileNameWithoutExtension(file);
                            // A pack may carry another project's filter. Keep that filter and its icon local.
                            var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var pair in index)
                            {
                                var entry = zip.GetEntry(pair.Value.FullName.Substring(0, pair.Value.FullName.Length - 4));
                                if (!entry.FullName.EndsWith(" Filter.Prefab", StringComparison.OrdinalIgnoreCase) ||
                                    entry.Name.Equals(package.Name + " Filter.Prefab", StringComparison.OrdinalIgnoreCase)) continue;
                                ignored.Add(pair.Key);
                                using (var reader = new StreamReader(entry.Open()))
                                    ignored.UnionWith(PackageValidation.References(reader.ReadToEnd()));
                                var prefix = Path.GetFileNameWithoutExtension(entry.Name) + "_";
                                foreach (var locale in index.Where(i => i.Value.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                                    ignored.Add(locale.Key);
                            }
                            package.Assets.UnionWith(index.Keys.Where(id => !ignored.Contains(id)));
                        }
                    }
                    catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
                    { warn("Cannot index " + file + ". " + e.Message); }
                }
                if (package.Assets.Count > 0) result.Add(package);
            }
            return result.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
