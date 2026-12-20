using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Colossal;
using Colossal.IO.AssetDatabase;
using Game.UI.Editor;
using Game.Prefabs;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace MW.EditorTools.Modules.PackageAppend
{
    internal sealed class PackageWorkspace
    {
        private static string DirectoryPath => Path.Combine(UnityEngine.Application.persistentDataPath, ".packages");
        private static readonly MethodInfo Build = AccessTools.DeclaredMethod(typeof(PackageHelper), "BuildPackage");
        private PrefabAsset[] assets = Array.Empty<PrefabAsset>();
        private readonly PackageCatalog catalog = new PackageCatalog();
        private List<PublishedPackage> published = new List<PublishedPackage>();

        private async Task RefreshPublished()
        {
            var mods = Path.Combine(UnityEngine.Application.persistentDataPath, ".cache", "Mods");
            published = await Task.Run(() => PublishedPackage.Discover(mods, message => Mod.Log.Warn(message)));
        }

        private async Task<PackageRules> ResolveRules(Request command, params string[] outputs)
        {
            var folder = DirectoryPath;
            var selected = new HashSet<string>(SelectedAssetIds(command.assets).Select(id => id.ToString()), StringComparer.OrdinalIgnoreCase);
            await RefreshPublished();
            return await Task.Run(() => PackageRules.Resolve(command.rules, name => PackagePathIn(folder, name), published, selected, outputs));
        }

        private int requestNumber;
        private PackageOperation currentOperation;
        private const string StoppingMessage = "Stopping safely. Waiting for the current step to finish…";
        private bool busy;
        private string pendingPath, pendingHash, pendingToken;
        private static string ProfilePath => Path.Combine(DirectoryPath, "MWEditorTools.profiles.json");
        private static JObject Profiles() => File.Exists(ProfilePath) ? JObject.Parse(File.ReadAllText(ProfilePath)) : new JObject();
        private JObject lastOutput = new JObject();
        private JArray assetRows = new JArray();

        internal sealed class Request
        {
            public string action { get; set; }
            public string package { get; set; }
            public string name { get; set; }
            public string backup { get; set; }
            public bool saveBackup { get; set; } = true;
            public PackageRules.Rule[] rules { get; set; }
            public string confirmation { get; set; }
            public int[] assets { get; set; }
        }

        internal async Task Handle(string json, Action<string> publish)
        {
            if (json == "stop:" + requestNumber)
            {
                if (currentOperation?.Stop() == true)
                    publish(new JObject { ["busy"] = true, ["stopping"] = true, ["stage"] = StoppingMessage }.ToString());
                return;
            }
            if (busy || string.IsNullOrEmpty(json) || json.Length > 65536) return;
            busy = true;
            var operation = new PackageOperation();
            int currentRequest = ++requestNumber;
            var state = new JObject();
            bool refresh = false;
            bool preview = false;
            Request command = null;
            string action = null;
            double shownProgress = 0;
            var reporter = (IProgress<(string, double?)>)new Progress<(string, double?)>(update =>
            {
                if (!busy || currentRequest != requestNumber) return;
                if (update.Item2.HasValue) shownProgress = Math.Max(shownProgress, Math.Min(1, update.Item2.Value));
                publish(new JObject
                {
                    ["busy"] = true, ["scanning"] = preview, ["canStop"] = currentOperation?.CanStop == true, ["operationId"] = currentRequest,
                    ["stopping"] = operation.Stopping, ["stage"] = operation.Stopping ? StoppingMessage : update.Item1,
                    ["progress"] = update.Item2.HasValue ? new JValue(shownProgress) : JValue.CreateNull()
                }.ToString());
            });
            void Report(string stage, double? progress = null) => reporter.Report((stage, progress));
            try
            {
                command = Newtonsoft.Json.JsonConvert.DeserializeObject<Request>(json);
                action = command.action;
                preview = action == "dependencies";
                if (preview || action == "create" || action == "append" || action == "check")
                    currentOperation = operation;
                Directory.CreateDirectory(DirectoryPath);
                if (action == "saveProfile")
                {
                    var profiles = Profiles();
                    var key = Path.GetFileName(PackagePath(command.name));
                    profiles[key] = JArray.FromObject(command.rules ?? Array.Empty<PackageRules.Rule>());
                    var temp = ProfilePath + "." + Guid.NewGuid().ToString("N");
                    File.WriteAllText(temp, profiles.ToString());
                    if (File.Exists(ProfilePath)) File.Replace(temp, ProfilePath, null);
                    else File.Move(temp, ProfilePath);
                    state["status"] = "Saved dependency profile for " + key;
                }
                else if (refresh = command.action == "list")
                {
                    await RefreshPublished();
                    var saved = AssetDatabase.user.GetAssets<PrefabAsset>(default);
                    var packagedFilters = AssetDatabase.packages.GetAssets<PrefabAsset>(default)
                        .Where(IsPrefabType<AssetPackPrefab>);
                    var current = saved.Concat(packagedFilters)
                        .GroupBy(asset => asset.id.guid)
                        .Select(matches => matches.First())
                        .OrderBy(asset => asset.GetMeta().displayName ?? asset.name).ToArray();
                    var rows = new JArray(current.Select((asset, index) => new JObject
                    {
                        ["id"] = index, ["key"] = asset.id.guid.ToString(),
                        ["sourceName"] = asset.name, ["name"] = asset.GetMeta().displayName ?? asset.name, ["render"] = IsPrefabType<RenderPrefab>(asset)
                    }));
                    assets = current;
                    assetRows = rows;
                }
                else if (preview)
                {
                    publish(new JObject { ["busy"] = true, ["scanning"] = true, ["canStop"] = true, ["operationId"] = currentRequest,
                        ["stage"] = "Reading dependency rules", ["progress"] = 0 }.ToString());
                    await Task.Delay(50);
                    operation.Check();
                    var existing = string.IsNullOrEmpty(command.package) ? null : PackagePath(command.package);
                    var folder = DirectoryPath;
                    var outputPath = Destination(command, existing);
                    var rules = await ResolveRules(command, existing, outputPath);
                    var collector = await Collect(command.assets, rules, (n,total) =>
                        Report($"Collecting selected prefabs ({n}/{total})", .03 + .32 * n / total), operation);
                    var selected = SelectedAssetIds(command.assets);
                    Report("Checking asset references", .36);
                    var (files, manifest) = await CompleteDependencies(collector, existing, selected, rules, false,
                        (n,total) => Report($"Checking assets ({n}/{total})", .38 + .29 * n / Math.Max(1,total)), operation);
                    var selectedKeys = new HashSet<string>(selected.Select(id => id.ToString()), StringComparer.OrdinalIgnoreCase);
                    var dependencies = new HashSet<string>(rules.External, StringComparer.OrdinalIgnoreCase);
                    long size = 0;
                    var labels = new List<string>();
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var file in files)
                    {
                        operation.Check();
                        if (!selected.Contains(file.id.guid))
                        {
                            dependencies.Add(file.id.guid.ToString());
                            labels.Add($"{file.name} ({file.GetType().Name})");
                        }
                        if (command.rules?.Length > 0 || rules.External.Count > 0)
                            using (var stream = file.GetReadStream()) size += stream.Length;
                        if (timer.ElapsedMilliseconds >= 8) { await Task.Yield(); timer.Restart(); }
                    }
                    Report("Looking for matching local packages", .70);
                    var detected = await Task.Run(() => catalog.Find(folder, existing, selectedKeys, dependencies, rules.Warnings,
                        (n,total) => { operation.Check(); if (n == total || n % Math.Max(1,total / 12) == 0)
                            Report($"Matching local packages ({n}/{total})", .70 + .26 * n / total); }));
                    Report("Preparing dependency lists", .97);
                    var mods = new JArray(manifest.modDependencies.OrderBy(id => id, StringComparer.Ordinal));
                    state["dependencyPreview"] = new JObject
                    {
                        ["package"] = command.package ?? string.Empty,
                        ["assets"] = new JArray(command.assets),
                        ["automatic"] = new JArray(rules.Automatic), ["detected"] = detected, ["optional"] = new JArray(rules.OptionalPackages),
                        ["matches"] = rules.Matches, ["warnings"] = rules.Warnings,
                        ["bytes"] = size, ["excludedBytes"] = rules.ExcludedBytes,
                        ["included"] = new JArray(labels.OrderBy(label => label, StringComparer.OrdinalIgnoreCase)),
                        ["mods"] = mods,
                        ["modNames"] = mods.Count == 0 ? new JObject() : await ResolveModNames(mods),
                        ["dlcs"] = new JArray(manifest.dlcDependencies.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
                    };
                }
                else
                {
                    if (action == "create" || action == "append") Report("Preparing package and dependency rules", .01);
                    else Report("Opening package");
                    // Give the editor time to publish and render this stage before synchronous native work.
                    await Task.Delay(100);
                    operation.Check();
                    string package;
                    PackageRules active = null;
                    switch (command.action)
                    {
                        case "create":
                            var createName = CreateName(command);
                            package = CreatePath(createName);
                            active = await ResolveRules(command, package);
                            operation.Check();
                            string expected = null;
                            if (File.Exists(package))
                            {
                                if (command.confirmation == null)
                                {
                                    pendingHash = await Task.Run(() => PackageUpdate.Fingerprint(package));
                                    operation.Check();
                                    pendingPath = package;
                                    pendingToken = Guid.NewGuid().ToString("N");
                                    state["overwrite"] = new JObject { ["name"] = Path.GetFileName(package), ["token"] = pendingToken };
                                    return;
                                }
                                if (pendingPath != package || pendingToken != command.confirmation)
                                    throw new IOException("Please confirm the current package again.");
                                expected = pendingHash;
                                pendingToken = null;
                            }
                            else
                            {
                                if (command.confirmation != null) throw new IOException("The package no longer exists.");
                                EnsureNew(package);
                            }
                            var creation = await Collect(command.assets, active, (n,total) =>
                                Report($"Collecting selected prefabs ({n}/{total})", .02 + .23 * n / Math.Max(1,total)), operation);
                            if (!command.saveBackup && !PackagePanelAppend.CreateBackupOptionAvailable)
                                throw new InvalidOperationException("The game backup setting is unavailable on this build.");
                            Report("Checking asset references", .25);
                            var (files, createManifest) = await CompleteDependencies(creation, null, SelectedAssetIds(command.assets), active, true,
                                (n,total) => Report($"Checking assets ({n}/{total})", .25 + .13 * n / Math.Max(1,total)), operation);
                            Report($"Preparing {files.Length} assets and dependencies", .38);
                            await Task.Delay(100);
                            operation.Check();
                            var savedBackup = await Create(createName, package, creation.mainAsset, files, createManifest, SelectedAssetIds(command.assets),
                                command.saveBackup, (label, fraction) => Report(label, fraction),
                                staged => Task.Run(() => Inspect(staged, state, true, (verified, total) =>
                                {
                                    operation.Check();
                                    Report($"Verifying archive ({verified}/{total} entries)", .82 + (expected == null ? .16 : .11) * verified / Math.Max(1, total));
                                }, true, active)), active, expected, operation);
                            state["status"] = savedBackup == null ? "Package created." : "Package overwritten. Backup: " + savedBackup;
                            break;
                        case "append":
                            package = PackagePath(command.package);
                            var destination = string.IsNullOrWhiteSpace(command.name) ? package : PackagePath(command.name);
                            if (!string.Equals(package, destination, StringComparison.OrdinalIgnoreCase)) EnsureNew(destination);
                            active = await ResolveRules(command, package, destination);
                            var collector = await Collect(command.assets, active, (n,total) =>
                                Report($"Collecting selected prefabs ({n}/{total})", .02 + .23 * n / Math.Max(1,total)), operation);
                            Report("Checking assets and existing archive", .25);
                            var (appendAssets, appendManifest) = await CompleteDependencies(collector, package, SelectedAssetIds(command.assets), active, false,
                                (n,total) => Report($"Checking assets ({n}/{total})", .25 + .13 * n / Math.Max(1,total)), operation);
                            var backup = await Task.Run(() => PackagePanelAppend.AppendAssets(appendAssets, package,
                                command.backup, destination, appendManifest.modDependencies, appendManifest.dlcDependencies,
                                (label, fraction) => { operation.Check(); Report(label, .38 + .60 * fraction); }, command.saveBackup, true, false, active, operation));
                            package = destination;
                            state["status"] = backup == null ? "Selected assets are already present." :
                                backup.Length == 0 ? "Package written." : "Package written. Backup: " + backup;
                            break;
                        case "view":
                        case "check":
                            package = PackagePath(command.package);
                            break;
                        default: throw new ArgumentException("Unknown package command.");
                    }
                    if (action != "create")
                    {
                        Report(action == "view" ? "Reading prefab list" : "Checking prefab references",
                            action == "append" ? .94 : (double?)null);
                        await Task.Run(() => Inspect(package, state, action != "view", (verified, total) =>
                        {
                            operation.Check();
                            double fraction = (double)verified / Math.Max(1, total);
                            Report($"Verifying archive ({verified}/{total} entries)",
                                action == "append" ? .94 + .05 * fraction : .99 * fraction);
                        }, false, active));
                    }
                    if (action == "check" && state["mods"] is JArray requiredMods && requiredMods.Count != 0)
                        state["modNames"] = await ResolveModNames(requiredMods);
                    if (action == "create" || action == "append") state["progress"] = 1;
                    if (action == "check") state["report"] = "sharing";
                }
                operation.Check();
            }
            catch (Exception) when (operation.Stopping)
            {
                state = new JObject { ["status"] = preview ? "Dependency scan stopped." :
                    action == "check" ? "Package check stopped." : "Packaging stopped. No package was written." };
                preview = false;
            }
            catch (Exception error)
            {
                state["error"] = (error is TargetInvocationException ? error.InnerException ?? error : error).Message;
                if (action == "check") state["report"] = "sharing";
                if (preview) state["dependencyPreview"] = new JObject
                {
                    ["error"] = state["error"],
                    ["package"] = command?.package ?? string.Empty,
                    ["assets"] = new JArray(command?.assets ?? Array.Empty<int>())
                };
            }
            finally
            {
                try
                {
                    state["published"] = new JArray(published.Select(p => new JObject {
                        ["key"] = p.Key, ["name"] = p.Name, ["id"] = p.Id,
                        ["roots"] = new JArray(assetRows.Where(row => p.Assets.Contains((string)row["key"])).Select(row => (string)row["key"]))
                    }));
                    state["packages"] = new JArray(Directory.EnumerateFiles(DirectoryPath, "*.cok").Select(Path.GetFileName)
                        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
                    state["assets"] = assetRows.DeepClone();
                    if (refresh || action == "saveProfile") state["profiles"] = Profiles();
                }
                catch (Exception error) { state["error"] = error.Message; }
                if (!refresh && !preview)
                {
                    lastOutput = (JObject)state.DeepClone();
                    lastOutput.Remove("packages");
                    lastOutput.Remove("published");
                    lastOutput.Remove("assets");
                }
                state["output"] = lastOutput.DeepClone();
                currentOperation = null;
                state["busy"] = busy = false;
                publish(state.ToString());
            }
        }

        private static bool IsPrefabType<T>(PrefabAsset asset) where T : PrefabBase
        {
            var instance = asset.GetInstance<PrefabBase>();
            if (instance != null) return instance is T;
            try
            {
                using (var reader = new StreamReader(asset.GetReadStream()))
                {
                    var header = new char[512];
                    var count = reader.ReadBlock(header, 0, header.Length);
                    return new string(header, 0, count).Contains("|" + typeof(T).FullName + ", Game");
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal static string Browse(string path)
        {
            var result = new JObject();
            try
            {
                if (path == null || path.Length > 4096) throw new ArgumentException("Invalid folder path.");
                if (path.Length == 0) path = DirectoryPath;
                if (path == "|")
                {
                    result["folders"] = new JArray(DriveInfo.GetDrives().Where(drive => drive.IsReady)
                        .Select(drive => new JObject { ["path"] = drive.RootDirectory.FullName, ["name"] = drive.Name }));
                }
                else
                {
                    var directory = new DirectoryInfo(path);
                    result["path"] = directory.FullName;
                    result["parent"] = directory.Parent?.FullName ?? "|";
                    result["folders"] = new JArray(directory.EnumerateDirectories().OrderBy(folder => folder.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(folder => new JObject { ["path"] = folder.FullName, ["name"] = folder.Name }));
                }
            }
            catch (Exception error) { result["error"] = error.Message; }
            return result.ToString();
        }

        private async Task<DependencyCollector> Collect(int[] ids, PackageRules rules, Action<int,int> progress = null, PackageOperation operation = null)
        {
            if (ids == null || ids.Length == 0 || ids.Any(id => id < 0 || id >= assets.Length))
                throw new ArgumentException("Select saved assets for the package.");
            var collector = new DependencyCollector();
            var selected = ids.Distinct().Select(id => assets[id]).ToArray();
            var previous = PackagePanelAppend.CollectCustomDependencies.Value;
            var previousProject = PackagePanelAppend.LocalProjectMods.Value;
            var previousRules = PackagePanelAppend.ActiveRules.Value;
            PackagePanelAppend.ActiveRules.Value = rules;
            PackagePanelAppend.CollectCustomDependencies.Value = true;
            PackagePanelAppend.LocalProjectMods.Value = ProjectModIds(selected.Select(asset => asset.id.guid));
            try
            {
                if (progress == null)
                {
                    collector.AddAsset(selected[0], true);
                    collector.AddAssets(selected.Skip(1));
                }
                else
                {
                    // Fresh collector: register all roots without refreshing. Mirror the loop in
                    // DependencyCollector.Refresh (IL_002c..004b) with a frame budget.
                    var visit = AccessTools.DeclaredMethod(typeof(DependencyCollector), "CollectDependencies", new[] { typeof(AssetData) });
                    if (visit == null) throw new InvalidOperationException("Incremental preview unavailable on this game build.");
                    foreach (var asset in selected) collector.AddAsset(asset, false);
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < selected.Length; i++)
                    {
                        operation?.Check();
                        visit.Invoke(collector, new object[] { selected[i] });
                        if (i % Math.Max(1,selected.Length / 24) == 0 || i + 1 == selected.Length)
                            progress(i + 1, selected.Length);
                        if (timer.ElapsedMilliseconds >= 8)
                        {
                            await Task.Yield();
                            timer.Restart();
                        }
                    }
                }
            }
            finally
            {
                PackagePanelAppend.CollectCustomDependencies.Value = previous;
                PackagePanelAppend.LocalProjectMods.Value = previousProject;
                PackagePanelAppend.ActiveRules.Value = previousRules;
            }
            if (collector.CompileAllAssets().Length == 0)
                throw new InvalidOperationException("The selected assets could not be collected.");
            return collector;
        }

        private HashSet<Hash128> SelectedAssetIds(IEnumerable<int> ids) =>
            new HashSet<Hash128>(ids.Select(index => assets[index].id.guid));

        private static string PublishedOwner(Hash128 id)
        {
            foreach (var database in AssetDatabase.global.databases.OfType<AssetDatabase<ParadoxMods>>())
                if (database.TryGetAsset(id, out IAssetData candidate) && candidate is AssetData asset)
                    return asset.GetMeta().platformID;
            return null;
        }

        private static HashSet<string> ProjectModIds(IEnumerable<Hash128> selected) =>
            new HashSet<string>((selected ?? Enumerable.Empty<Hash128>())
                .Where(id => AssetDatabase.user.TryGetAsset(id, out IAssetData _))
                .Select(PublishedOwner).Where(id => !string.IsNullOrEmpty(id)), StringComparer.OrdinalIgnoreCase);

        internal static bool IsValidExternal(Hash128 id, HashSet<string> requiredMods)
        {
            if (AssetDatabase.user.TryGetAsset(id, out IAssetData _)) return false;
            var owner = PublishedOwner(id);
            if (!string.IsNullOrEmpty(owner)) return requiredMods.Contains(owner);
            return AssetDatabase.global.TryGetAsset(id, out IAssetData asset) &&
                !PackagePanelAppend.IsCustomSource(asset.database) && !(asset.database is AssetDatabase<ParadoxMods>);
        }

        private static async Task<(AssetData[], PackageDependencies.Data)> CompleteDependencies(DependencyCollector collector, string existing,
            HashSet<Hash128> selected = null, PackageRules rules = null, bool stageExternal = false, Action<int,int> progress = null, PackageOperation operation = null)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var mods = new HashSet<string>(collector.modDependencies, StringComparer.OrdinalIgnoreCase);
            var projectMods = ProjectModIds(selected);
            var owners = new Dictionary<Hash128, string>();
            var materials = new Dictionary<string,AssetData>(StringComparer.OrdinalIgnoreCase);
            var textures = new Dictionary<string,AssetData>(StringComparer.OrdinalIgnoreCase);
            var retainedReferences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool IsExternalDependency(AssetData asset)
            {
                var id = asset.id.guid;
                if (rules != null)
                {
                    var key = id.ToString();
                    var extension = asset.GetMeta().extension;
                    if (TextureUsage.IsMaterial(extension)) materials[key] = asset;
                    if (TextureUsage.IsTexture(extension))
                    {
                        // Resolve texture rules only once every consumer has been collected.
                        textures[key] = asset;
                        if (rules.Contains(key)) return false;
                    }
                    if (rules.External.Contains(key)) return !stageExternal;
                    if (rules.Exclude(key, asset.name + " (" + asset.GetType().Name + ")", selected?.Contains(id) == true))
                    {
                        using (var stream = asset.GetReadStream()) rules.ExcludedBytes += stream.Length;
                        return !stageExternal;
                    }
                    if (rules.IsEmbedded(key)) return false;
                }
                if (selected?.Contains(id) == true || asset.database is AssetDatabase<User>) return false;
                if (!owners.TryGetValue(id, out var owner))
                {
                    owner = PublishedOwner(id);
                    owners.Add(id, owner);
                }
                if (string.IsNullOrEmpty(owner)) return false;
                if (projectMods.Contains(owner)) return false;
                mods.Add(owner);
                return true;
            }
            var files = new List<AssetData>();
            var distinct = new HashSet<AssetData>();
            foreach (var asset in collector.CompileAllAssets().Select(PackagePanelAppend.PreferSavedAsset))
            {
                operation?.Check();
                if (!IsExternalDependency(asset) && distinct.Add(asset)) files.Add(asset);
                if (progress != null && timer.ElapsedMilliseconds >= 8) { await Task.Yield(); timer.Restart(); }
            }
            var included = new HashSet<Hash128>(files.Select(asset => asset.id.guid));
            var references = new Queue<Hash128>();
            var requested = new HashSet<Hash128>();
            var additional = new DependencyCollector { collectRootReverseDependencies = false };
            void ReadExisting()
            {
                using (var archive = ZipFile.OpenRead(existing))
                {
                    var previousManifest = archive.GetEntry("package.deps");
                    if (previousManifest != null)
                        using (var reader = new StreamReader(previousManifest.Open()))
                            mods.UnionWith(JObject.Parse(reader.ReadToEnd())["modDependencies"]?.Values<string>() ?? Enumerable.Empty<string>());
                    var index = PackageValidation.Index(archive);
                    if (rules != null)
                    {
                        var storedTextures = TextureUsage.TextureIds(index).Where(rules.Contains).ToArray();
                        if (storedTextures.Length > 0)
                        {
                            var usage = new TextureUsage(storedTextures);
                            usage.ReadArchive(archive, index, rules.External, operation);
                            foreach (var texture in storedTextures) rules.ClassifyTexture(texture, usage);
                        }
                    }
                    foreach (var id in index.Keys)
                    {
                        if (rules?.Exclude(id, id, false) == true)
                            throw new InvalidDataException("An external asset is already embedded. Rebuild instead of appending.");
                        included.Add(Hash128.Parse(id));
                    }
                    foreach (var id in PackageValidation.References(archive)) Enqueue(id);
                }
            }
            if (existing != null)
            {
                if (progress != null) await Task.Run(ReadExisting);
                else ReadExisting();
            }
            void Enqueue(string id)
            {
                var guid = Hash128.Parse(id);
                if (!included.Contains(guid) && requested.Add(guid)) references.Enqueue(guid);
            }
            void Add(AssetData asset)
            {
                asset = PackagePanelAppend.PreferSavedAsset(asset);
                if (!IsExternalDependency(asset) && included.Add(asset.id.guid)) files.Add(asset);
            }

            var previous = PackagePanelAppend.CollectCustomDependencies.Value;
            var previousProject = PackagePanelAppend.LocalProjectMods.Value;
            var previousRules = PackagePanelAppend.ActiveRules.Value;
            PackagePanelAppend.ActiveRules.Value = rules;
            PackagePanelAppend.CollectCustomDependencies.Value = true;
            PackagePanelAppend.LocalProjectMods.Value = projectMods;
            try
            {
                int scanned = 0, reported = -100;
                while (scanned < files.Count || references.Count != 0)
                {
                    while (scanned < files.Count)
                    {
                        operation?.Check();
                        if (progress != null && timer.ElapsedMilliseconds >= 8)
                        {
                            if (scanned - reported >= Math.Max(20, files.Count / 16))
                            {
                                progress(scanned, files.Count);
                                reported = scanned;
                            }
                            await Task.Yield();
                            timer.Restart();
                        }
                        if (!(files[scanned++] is PrefabAsset prefab)) continue;
                        using (var reader = new StreamReader(prefab.GetReadStream()))
                            foreach (var id in PackageValidation.References(reader.ReadToEnd()))
                            {
                                if (rules?.External.Contains(prefab.id.guid.ToString()) != true) retainedReferences.Add(id);
                                Enqueue(id);
                            }

                        if (!PackagePanelAppend.IsCustomSource(prefab.database) ||
                            ReferenceEquals(prefab.database, AssetDatabase.user) || !IsPrefabType<AssetPackPrefab>(prefab)) continue;
                        var source = prefab.GetMeta();
                        foreach (var locale in prefab.database.GetAssets(SearchFilter<LocaleAsset>.ByCondition(candidate =>
                        {
                            var meta = candidate.GetMeta();
                            return meta.package == source.package &&
                                meta.fileName.StartsWith(source.fileName + "_", StringComparison.OrdinalIgnoreCase);
                        }))) Add(locale);
                    }

                    var roots = new List<AssetData>();
                    while (references.Count != 0)
                    {
                        operation?.Check();
                        if (progress != null && timer.ElapsedMilliseconds >= 8) { await Task.Yield(); timer.Restart(); }
                        var id = references.Dequeue();
                        if (included.Contains(id)) continue;
                        if (!AssetDatabase.user.TryGetAsset(id, out IAssetData candidate) &&
                            !AssetDatabase.packages.TryGetAsset(id, out candidate))
                            AssetDatabase.global.TryGetAsset(id, out candidate);
                        if (candidate == null && rules?.Exclude(id.ToString(), id.ToString(), selected?.Contains(id) == true) == true)
                            continue;
                        if (candidate is AssetData asset && !(asset is PackageAsset) && !IsExternalDependency(asset) &&
                            (PackagePanelAppend.IsCustomSource(asset.database) || PackagePanelAppend.IsLocalProjectAsset(asset) || rules?.IsEmbedded(id.ToString()) == true))
                        {
                            Add(asset);
                            roots.Add(asset);
                        }
                    }
                    if (roots.Count == 0) continue;
                    if (progress != null) await Task.Yield();
                    additional.AddAssets(roots);
                    foreach (var dependency in additional.CompileAllAssets()) Add(dependency);
                }
            }
            finally
            {
                PackagePanelAppend.CollectCustomDependencies.Value = previous;
                PackagePanelAppend.LocalProjectMods.Value = previousProject;
                PackagePanelAppend.ActiveRules.Value = previousRules;
            }

            mods.UnionWith(additional.modDependencies);
            if (rules != null)
            {
                if (textures.Count > 0 && (rules.External.Count > 0 || textures.Keys.Any(rules.Contains)))
                {
                    var usage = new TextureUsage(textures.Keys);
                    usage.Keep(retainedReferences);
                    if (existing != null)
                        await Task.Run(() =>
                        {
                            using (var zip = ZipFile.OpenRead(existing))
                                usage.ReadArchive(zip, PackageValidation.Index(zip), rules.External, operation);
                        });
                    foreach (var material in materials)
                    {
                        operation?.Check();
                        using (var stream = material.Value.GetReadStream())
                            usage.Material(stream, rules.External.Contains(material.Key) && !usage.SharedOrLocal(material.Key));
                        if (progress != null && timer.ElapsedMilliseconds >= 8) { await Task.Yield(); timer.Restart(); }
                    }
                    foreach (var pair in textures)
                    {
                        var texture = pair.Value;
                        var id = pair.Key;
                        if (selected?.Contains(texture.id.guid) == true) continue;
                        rules.ClassifyTexture(id, usage);
                        rules.Exclude(id, texture.name + " (" + texture.GetType().Name + ")", false);
                        if (rules.External.Contains(id))
                            using (var stream = texture.GetReadStream()) rules.ExcludedBytes += stream.Length;
                    }
                    // Create still stages the full graph for native VT conversion.
                    if (!stageExternal) files.RemoveAll(file => rules.External.Contains(file.id.guid.ToString()));
                }
                mods.UnionWith(rules.Required);
                if (rules.Optional.Any(mods.Contains))
                    throw new InvalidDataException("An optional mod is already required by the package.");
            }
            var manifest = new PackageDependencies.Data
            {
                modDependencies = mods.ToArray(),
                dlcDependencies = collector.dlcDependencies.Concat(additional.dlcDependencies).Distinct()
                    .Select(Colossal.PSI.Common.PlatformManager.instance.GetDlcName).ToArray(),
                previews = collector.previews.Keys.ToArray()
            };
            return (files.ToArray(), manifest);
        }

        private static async Task<string> Create(string name, string package, AssetData mainAsset, AssetData[] assets,
            PackageDependencies.Data manifest, HashSet<Hash128> selected, bool saveBackup, Action<string, double> progress, Func<string, Task> verify, PackageRules rules, string expected, PackageOperation operation)
        {
            if (Build == null || !PackagePanelAppend.CreateOutputAvailable)
                throw new InvalidOperationException("Safe package creation is unavailable on this game build.");
            var folder = Path.Combine(UnityEngine.Application.persistentDataPath, "~Temp", "MWPackage-" + Guid.NewGuid().ToString("N"));
            var staged = Path.Combine(folder, Path.GetFileName(package));
            if (saveBackup && rules.External.Count != 0 && !PackagePanelAppend.BackupFilterAvailable)
                throw new InvalidOperationException("Cannot filter external assets from the source backup on this game build.");
            var previousBackup = PackagePanelAppend.SkipCreateBackup.Value;
            var previousOutput = PackagePanelAppend.CreateOutput.Value;
            Directory.CreateDirectory(folder);
            PackagePanelAppend.SkipCreateBackup.Value = !saveBackup;
            try
            {
                PackagePanelAppend.CreateOutput.Value =
                    AssetDatabase<Colossal.IO.AssetDatabase.Game>.GetInstance(new Colossal.IO.AssetDatabase.Game(folder));
                // The native serializer remaps references if their targets are absent during build.
                var readTimer = System.Diagnostics.Stopwatch.StartNew();
                var expectedReferences = new Dictionary<string, HashSet<string>>();
                if (rules.External.Count != 0)
                {
                    var retained = assets.OfType<PrefabAsset>().Where(a => !rules.External.Contains(a.id.guid.ToString())).ToArray();
                    int checkedCount = 0;
                    foreach (var asset in retained)
                    {
                        if (checkedCount % Math.Max(1, retained.Length / 20) == 0)
                            progress($"Reading prefab references ({checkedCount}/{retained.Length})", .38 + .05 * checkedCount / retained.Length);
                        checkedCount++;
                        if (readTimer.ElapsedMilliseconds >= 8) { await Task.Yield(); readTimer.Restart(); }
                        operation.Check();
                        using (var reader = new StreamReader(asset.GetReadStream()))
                        {
                            var refs = new HashSet<string>(PackageValidation.References(reader.ReadToEnd())
                                .Where(rules.External.Contains), StringComparer.OrdinalIgnoreCase);
                            if (refs.Count != 0) expectedReferences[asset.id.guid.ToString()] = refs;
                        }
                    }
                }
                progress($"Building package ({assets.Length} assets)", .43);
                await Task.Yield();
                operation.Check();
                // The game reports a fraction of the prefab resave pass, not of the entire build.
                // Limit queued notifications when the game processes many prefabs in one frame.
                int lastPercent = -1;
                Action<string, float> nativeProgress = (label, fraction) =>
                {
                    if (float.IsNaN(fraction) || float.IsInfinity(fraction)) return;
                    var value = Math.Max(0, Math.Min(1, fraction));
                    int percent = (int)(100 * value);
                    if (percent <= lastPercent && value < 1) return;
                    lastPercent = percent;
                    progress(value >= 1 ? "Building textures and writing package" :
                        string.IsNullOrWhiteSpace(label) ? "Saving prefabs" : label, .43 + .22 * value);
                };
                var priorConversion = PackageConversion.Current.Value;
                PackageAsset result;
                try
                {
                    PackageConversion.Current.Value = new PackageConversion(rules, operation, progress);
                    result = await (Task<PackageAsset>)Build.Invoke(null, new object[]
                    {
                        name, mainAsset, assets, manifest, nativeProgress
                    });
                }
                finally { PackageConversion.Current.Value = priorConversion; }
                operation.Check();
                if (result == null || !File.Exists(staged) || !File.Exists(staged + ".cid"))
                    throw new IOException("The native builder did not produce a complete staged package.");
                if (rules.External.Count != 0)
                {
                    progress("Removing external assets", .68);
                    await Task.Run(() =>
                    {
                        PackageUpdate.StripExternal(staged, rules, operation, (label, fraction) => progress(label, .68 + .06 * fraction));
                        progress("Verifying retained references", .74);
                        using (var archive = ZipFile.OpenRead(staged))
                        {
                            var index = PackageValidation.Index(archive);
                            foreach (var pair in expectedReferences)
                            {
                                operation.Check();
                                if (!index.TryGetValue(pair.Key, out var sidecar))
                                    throw new InvalidDataException("Missing referencing prefab " + pair.Key);
                                var nameInZip = sidecar.FullName.Substring(0, sidecar.FullName.Length - 4);
                                using (var reader = new StreamReader(archive.GetEntry(nameInZip).Open()))
                                    if (!pair.Value.IsSubsetOf(PackageValidation.References(reader.ReadToEnd())))
                                        throw new InvalidDataException("External references changed in " + nameInZip);
                            }
                        }
                    });
                }
                progress("Checking staged package dependencies", .75);
                var (missing, repairManifest) = await CompleteDependencies(new DependencyCollector { collectRootReverseDependencies = false },
                    staged, selected, rules, false, (n,total) => progress($"Checking staged assets ({n}/{total})", .75 + .03 * n / Math.Max(1,total)), operation);
                if (missing.Length != 0)
                    await Task.Run(() => PackagePanelAppend.AppendAssets(missing, staged, null, null,
                        repairManifest.modDependencies, repairManifest.dlcDependencies,
                        (label, fraction) => { operation.Check(); progress(label, .78 + .04 * fraction); }, false, true, true, rules));
                operation.Check();
                progress("Verifying package contents", .82);
                await verify(staged);
                operation.Check();
                if (expected != null)
                    return await Task.Run(() => PackageUpdate.ReplaceVerified(package, staged, expected, operation, (label, fraction) => progress(label, .93 + .06 * fraction)));
                progress("Saving verified package", .99);
                await Task.Yield();
                EnsureNew(package);
                operation.Commit();
                // Publish the sidecar first so the game can discover the archive with its assigned ID.
                File.Move(staged + ".cid", package + ".cid");
                try { File.Move(staged, package); }
                catch
                {
                    File.Delete(package + ".cid");
                    throw;
                }
                return null;
            }
            finally
            {
                PackagePanelAppend.CreateOutput.Value = previousOutput;
                PackagePanelAppend.SkipCreateBackup.Value = previousBackup;
                Directory.Delete(folder, true);
            }
        }

        private string CreateName(Request command)
        {
            if (command.assets == null || command.assets.Length == 0 || command.assets[0] < 0 || command.assets[0] >= assets.Length)
                throw new ArgumentException("Select saved assets for the package.");
            return Path.GetFileNameWithoutExtension(PackagePath(string.IsNullOrWhiteSpace(command.name)
                ? assets[command.assets[0]].name : command.name));
        }

        private static string CreatePath(string name)
        {
            var policy = (IPathEscapePolicy)AccessTools.Field(typeof(FileSystemDataSource), "kPathEscapePolicy").GetValue(null);
            return Path.Combine(DirectoryPath, ((AssetDataPath)name).ToPath(policy) + ".cok");
        }

        private string Destination(Request command, string existing) => existing == null
            ? CreatePath(CreateName(command))
            : string.IsNullOrWhiteSpace(command.name) ? existing : PackagePath(command.name);

        private static string PackagePath(string name) => PackagePathIn(DirectoryPath, name);

        private static string PackagePathIn(string folder, string name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name == "." || name == ".." || name.EndsWith(".", StringComparison.Ordinal))
                throw new ArgumentException("Enter a valid .cok filename.");
            return Path.Combine(folder, name.EndsWith(".cok", StringComparison.OrdinalIgnoreCase) ? name : name + ".cok");
        }

        private static void EnsureNew(string path)
        {
            if (File.Exists(path) || File.Exists(path + ".cid")) throw new IOException("A package already uses that filename.");
        }

        private async Task<JObject> ResolveModNames(JArray requiredMods)
        {
            var names = new JObject();
            foreach (var p in published) names[p.Id] = p.Name;
            try
            {
                var platform = Colossal.PSI.Common.PlatformManager.instance
                    .GetPSI<Colossal.PSI.PdxSdk.PdxSdkPlatform>("PdxSdk");
                if (platform == null) return names;
                var required = new System.Collections.Generic.HashSet<string>(requiredMods.Values<string>(), StringComparer.Ordinal);
                var activeMods = await platform.GetModsInActivePlaysetAsync();
                if (activeMods != null)
                    foreach (var mod in activeMods)
                        if (!string.IsNullOrWhiteSpace(mod.displayName) && required.Contains(mod.id))
                            names[mod.id] = mod.displayName;
            }
            catch (Exception error)
            {
                Mod.Log.Warn("Could not look up package dependency names: " + error.Message);
            }
            return names;
        }

        private static void Inspect(string package, JObject state, bool check, Action<int, int> progress, bool requireEmbeddedCustom = false, PackageRules rules = null)
        {
            state["selected"] = Path.GetFileName(package);
            using (var zip = ZipFile.OpenRead(package))
            {
                state["prefabs"] = new JArray(PackageValidation.PrefabPaths(zip));
                if (!check) return;
                var manifest = zip.GetEntry("package.deps") ?? throw new InvalidDataException("Missing package dependency manifest.");
                JObject dependencies;
                using (var reader = new StreamReader(manifest.Open())) dependencies = JObject.Parse(reader.ReadToEnd());
                state["mods"] = dependencies["modDependencies"];
                var requiredMods = new HashSet<string>(dependencies["modDependencies"]?.Values<string>() ??
                    Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                rules?.Validate(zip, requiredMods);
                state["dlcs"] = dependencies["dlcDependencies"];
                var external = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var local = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                PackageValidation.Check(zip, id =>
                {
                    external.Add(id);
                    if (rules?.External.Contains(id) == true) return true;
                    if (requireEmbeddedCustom) return IsValidExternal(Hash128.Parse(id), requiredMods);
                    if (requiredMods.Contains(PublishedOwner(Hash128.Parse(id)))) return true;
                    if (!AssetDatabase.global.TryGetAsset(Hash128.Parse(id), out IAssetData dependency)) return false;
                    if (ReferenceEquals(dependency.database, AssetDatabase.user) || ReferenceEquals(dependency.database, AssetDatabase.packages))
                        local.Add(id);
                    return true;
                });
                using (var native = new ICSharpCode.SharpZipLib.Zip.ZipFile(package))
                {
                    int total = checked((int)native.Count);
                    int verified = 0;
                    int interval = Math.Max(1, total / 50);
                    progress(0, total);
                    if (!native.TestArchive(true, ICSharpCode.SharpZipLib.Zip.TestStrategy.FindFirstError, (status, _) =>
                    {
                        if (status.Operation != ICSharpCode.SharpZipLib.Zip.TestOperation.EntryComplete) return;
                        verified++;
                        if (verified % interval == 0 || verified == total) progress(verified, total);
                    }))
                        throw new InvalidDataException("The archive failed the integrity check.");
                    foreach (ICSharpCode.SharpZipLib.Zip.ZipEntry entry in native)
                        if (entry.IsFile && entry.CompressionMethod != ICSharpCode.SharpZipLib.Zip.CompressionMethod.Stored)
                            throw new InvalidDataException("The game requires stored archive entries: " + entry.Name);
                }
                state["external"] = new JArray(external.OrderBy(id => id));
                state["localReferences"] = local.Count;
                state["validation"] = local.Count == 0
                    ? "Archive and reference checks passed. Recipients need the listed dependencies."
                    : "Review before sharing: " + local.Count + " references resolve through your local asset library.";
            }
        }
    }
}
