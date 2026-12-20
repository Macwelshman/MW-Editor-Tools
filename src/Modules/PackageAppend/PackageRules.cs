using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace MW.EditorTools.Modules.PackageAppend
{
    internal sealed class PackageRules
    {
        internal sealed class Rule
        {
            public string source { get; set; }
            public string mode { get; set; }
            public string mod { get; set; }
        }

        private readonly Dictionary<string, Rule> suppliers = new Dictionary<string, Rule>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<Rule> matched = new HashSet<Rule>();
        internal readonly HashSet<string> External = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal long ExcludedBytes { get; set; }
        internal bool Contains(string id) => suppliers.ContainsKey(id);
        private readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly JArray Matches = new JArray();
        internal readonly JArray Warnings = new JArray();
        internal IEnumerable<string> Required => matched.Where(r => r.mode == "required").Select(r => r.mod);
        internal IEnumerable<string> OptionalPackages => matched.Where(r => r.mode == "optional")
            .Select(Label).OrderBy(name => name, StringComparer.OrdinalIgnoreCase);
        internal IEnumerable<string> Optional => matched.Where(r => r.mode == "optional").Select(r => r.mod).Where(id => !string.IsNullOrEmpty(id));

        internal PackageRules(Rule[] rules, Func<string,string> resolve, params string[] outputs)
        {
            foreach (var rule in rules ?? Array.Empty<Rule>())
            {
                if (rule == null || (rule.mode != "optional" && rule.mode != "required" && rule.mode != "embedded"))
                    throw new InvalidDataException("Choose a dependency treatment.");
                var source = resolve(rule.source);
                if (outputs.Contains(source, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException("The package you're creating cannot also be selected as a dependency.");
                rule.mod = rule.mod?.Trim();
                if ((rule.mode == "required" || !string.IsNullOrEmpty(rule.mod)) &&
                    !Regex.IsMatch(rule.mod ?? "", @"\A[1-9][0-9]{0,18}\z"))
                    throw new InvalidDataException("Enter a numeric Paradox Mods ID for " + rule.source);
                using (var zip = ZipFile.OpenRead(source))
                {
                    if (zip.GetEntry("package.deps") == null) throw new InvalidDataException("Missing manifest in " + rule.source);
                    foreach (var id in PackageValidation.Index(zip).Keys)
                    {
                        if (suppliers.TryGetValue(id, out var other))
                            throw new InvalidDataException("Duplicate CID " + id + " in " + other.source + " and " + rule.source);
                        suppliers.Add(id, rule);
                    }
                }
            }
        }

        private readonly Dictionary<Rule,string> labels = new Dictionary<Rule,string>();
        internal IEnumerable<string> Automatic => matched.Where(r => labels.ContainsKey(r) && r.mode == "required").Select(r => r.source);

        internal static PackageRules Resolve(Rule[] input, Func<string,string> resolve, IEnumerable<PublishedPackage> published,
            HashSet<string> selected, params string[] outputs)
        {
            var all = input ?? Array.Empty<Rule>();
            bool Published(Rule rule) => rule?.source?.StartsWith("pdx:", StringComparison.Ordinal) == true;
            var result = new PackageRules(all.Where(r => !Published(r)).ToArray(), resolve, outputs);
            var overrides = all.Where(Published).ToDictionary(r => r.source);
            var eligible = published.Where(p => !p.Assets.Overlaps(selected) && !outputs.Any(path =>
                string.Equals(Path.GetFileNameWithoutExtension(path), p.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
            foreach (var key in overrides.Keys)
                if (!eligible.Any(p => p.Key == key))
                    throw new InvalidDataException("Published dependency " + key + " is unavailable or part of the current project. Remove its rule and refresh.");
            var manual = new HashSet<string>(result.suppliers.Keys, StringComparer.OrdinalIgnoreCase);
            var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in eligible.OrderByDescending(p => overrides.ContainsKey(p.Key)))
            {
                var specified = overrides.TryGetValue(p.Key, out var choice);
                var mode = specified ? choice.mode : "required";
                if (mode != "required" && mode != "optional" && mode != "embedded")
                    throw new InvalidDataException("Choose a dependency treatment.");
                var rule = new Rule { source = p.Key, mode = mode, mod = p.Id };
                result.labels[rule] = p.Name + " (" + p.Id + ")";
                foreach (var id in p.Assets)
                {
                    if (manual.Contains(id))
                    {
                        if (specified) throw new InvalidDataException("Overlapping dependency rules for " + p.Name + ". Choose one supplier.");
                        continue;
                    }
                    if (specified) manual.Add(id);
                    if (ambiguous.Contains(id)) continue;
                    if (result.suppliers.ContainsKey(id))
                    {
                        // Shared CIDs alone cannot establish which published mod owns an asset.
                        result.suppliers.Remove(id);
                        ambiguous.Add(id);
                    }
                    else result.suppliers.Add(id, rule);
                }
            }
            return result;
        }

        private string Label(Rule rule) => labels.TryGetValue(rule, out var name) ? name : rule.source;

        private readonly HashSet<string> keptTextures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal void ClassifyTexture(string id, TextureUsage usage)
        {
            if (usage.SharedOrLocal(id))
            {
                keptTextures.Add(id);
                External.Remove(id);
            }
            else if (usage.ExternalOnly(id) && !IsEmbedded(id) && !keptTextures.Contains(id))
                External.Add(id);
        }

        internal bool Exclude(string id, string label, bool selected)
        {
            if (keptTextures.Contains(id) || !suppliers.TryGetValue(id, out var rule)) return false;
            if (selected && rule.mode != "embedded") throw new InvalidDataException("Selected asset also marked external: " + label);
            if (!seen.Add(id)) return External.Contains(id);
            if (matched.Add(rule) && rule.mode == "optional")
                Warnings.Add("Without " + Label(rule) + ", references may be missing. Keep essential meshes, materials, icons and filters embedded or required.");
            Matches.Add(label + " · " + Label(rule) + " · " + rule.mode);
            if (rule.mode == "embedded") return false;
            External.Add(id);
            return true;
        }

        internal bool IsEmbedded(string id) => suppliers.TryGetValue(id, out var rule) && rule.mode == "embedded";

        internal void Validate(ZipArchive zip, HashSet<string> mods)
        {
            var index = PackageValidation.Index(zip);
            if (index.Keys.Any(id => !keptTextures.Contains(id) && suppliers.TryGetValue(id, out var rule) && rule.mode != "embedded")) throw new InvalidDataException("The builder embedded an external asset.");
            if (Required.Any(id => !mods.Contains(id))) throw new InvalidDataException("A required mod is missing from package.deps.");
            if (Optional.Any(mods.Contains)) throw new InvalidDataException("An optional mod is also required by this package.");
        }
    }
}
