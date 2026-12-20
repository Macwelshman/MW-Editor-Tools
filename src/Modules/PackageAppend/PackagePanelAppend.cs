using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using Colossal;
using Colossal.IO.AssetDatabase;
using Game.UI.Editor;
using HarmonyLib;
using ZipOutputStream = ICSharpCode.SharpZipLib.Zip.ZipOutputStream;
using ZipEntry = ICSharpCode.SharpZipLib.Zip.ZipEntry;
using CompressionMethod = ICSharpCode.SharpZipLib.Zip.CompressionMethod;

namespace MW.EditorTools.Modules.PackageAppend
{
    internal sealed class PackagePanelAppend : IDisposable
    {
        internal static readonly System.Threading.AsyncLocal<bool> SkipCreateBackup = new System.Threading.AsyncLocal<bool>();
        internal static readonly System.Threading.AsyncLocal<ILocalAssetDatabase> CreateOutput = new System.Threading.AsyncLocal<ILocalAssetDatabase>();
        internal static readonly System.Threading.AsyncLocal<bool> CollectCustomDependencies = new System.Threading.AsyncLocal<bool>();
        internal static readonly System.Threading.AsyncLocal<HashSet<string>> LocalProjectMods = new System.Threading.AsyncLocal<HashSet<string>>();
        private readonly Harmony harmony = new Harmony("MW.EditorTools.PackageAppend");

        internal PackagePanelAppend()
        {
            var addPackage = AccessTools.DeclaredMethod(typeof(PackageAssetExtensions), nameof(PackageAssetExtensions.AddAsset),
                new[] { typeof(ILocalAssetDatabase), typeof(AssetDataPath), typeof(ILocalAssetDatabase) });
            if (addPackage != null)
            {
                harmony.Patch(addPackage, prefix: new HarmonyMethod(typeof(PackagePanelAppend), nameof(StageCreatedPackage)));
                CreateOutputAvailable = true;
            }
            var buildClosure = typeof(PackageHelper).GetNestedType("<>c__DisplayClass3_0", System.Reflection.BindingFlags.NonPublic);
            var backup = buildClosure == null ? null : AccessTools.DeclaredMethod(buildClosure, "<BuildPackage>b__2");
            if (backup != null)
            {
                harmony.Patch(backup, prefix: new HarmonyMethod(typeof(PackagePanelAppend), nameof(AllowCreateBackup)),
                    transpiler: new HarmonyMethod(typeof(PackagePanelAppend), nameof(FilterBackupInputs)));
                CreateBackupOptionAvailable = true;
            }
            var vt = buildClosure == null ? null : AccessTools.DeclaredMethod(buildClosure, "<BuildPackage>g__BuildVT|7");
            if (vt != null)
                harmony.Patch(vt, transpiler: new HarmonyMethod(typeof(PackageConversion), nameof(PackageConversion.Optimize)));
            var register = AccessTools.DeclaredMethod(typeof(DependencyCollector), "RegisterReference");
            if (register != null)
                harmony.Patch(register, transpiler: new HarmonyMethod(typeof(PackagePanelAppend), nameof(IncludeCustomSources)));
            var traverse = AccessTools.DeclaredMethod(typeof(DependencyCollector), "CollectDependencies",
                new[] { typeof(AssetData), typeof(Stack<AssetData>) });
            if (traverse != null)
                harmony.Patch(traverse, transpiler: new HarmonyMethod(typeof(PackagePanelAppend), nameof(PreferSavedDependencies)));
            var prefabDependencies = AccessTools.DeclaredMethod(typeof(DependencyCollector), "CollectPrefabDependencies");
            if (prefabDependencies != null)
                harmony.Patch(prefabDependencies, transpiler: new HarmonyMethod(typeof(PackagePanelAppend), nameof(KeepFilterMembershipForwardOnly)));
        }

        internal static bool CreateBackupOptionAvailable { get; private set; }
        internal static bool CreateOutputAvailable { get; private set; }

        private static IEnumerable<CodeInstruction> IncludeCustomSources(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getMeta = AccessTools.Method(typeof(AssetData), nameof(AssetData.GetMeta), Type.EmptyTypes);
            var metaReads = code.Where(instruction => instruction.Calls(getMeta)).ToArray();
            if (metaReads.Length == 1)
            {
                metaReads[0].opcode = OpCodes.Call;
                metaReads[0].operand = AccessTools.DeclaredMethod(typeof(PackagePanelAppend), nameof(GetCollectedMeta));
            }
            var sites = code.Where(instruction => instruction.opcode == OpCodes.Isinst &&
                Equals(instruction.operand, typeof(AssetDatabase<User>))).ToArray();
            var getDatabase = AccessTools.PropertyGetter(typeof(AssetData), nameof(AssetData.database));
            int index = sites.Length == 1 ? code.IndexOf(sites[0]) : -1;
            if (index > 0 && code[index - 1].Calls(getDatabase))
            {
                code[index - 1].opcode = OpCodes.Nop;
                code[index - 1].operand = null;
                sites[0].opcode = OpCodes.Call;
                sites[0].operand = AccessTools.DeclaredMethod(typeof(PackagePanelAppend), nameof(IsCollectedSource));
            }
            return code;
        }

        internal static bool IsCustomSource(ILocalAssetDatabase database) =>
            database is AssetDatabase<User> || ReferenceEquals(database, AssetDatabase.packages);

        internal static AssetData PreferSavedAsset(AssetData asset) =>
            !(asset.database is AssetDatabase<User>) &&
            AssetDatabase.user.TryGetAsset(asset.id.guid, out IAssetData saved) &&
            saved is AssetData local && local.GetType() == asset.GetType() ? local : asset;

        private static IEnumerable<CodeInstruction> PreferSavedDependencies(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var pop = code.FindIndex(instruction => instruction.Calls(AccessTools.Method(typeof(Stack<AssetData>), "TryPop")));
            if (pop >= 0 && pop + 2 < code.Count && (code[pop + 1].opcode == OpCodes.Brfalse_S || code[pop + 1].opcode == OpCodes.Brfalse))
            {
                // Use the saved copy for both registration and the remainder of the native traversal.
                code.InsertRange(pop + 2, new[]
                {
                    new CodeInstruction(OpCodes.Ldloc_0),
                    new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(PackagePanelAppend), nameof(ResolveCollectedAsset))),
                    new CodeInstruction(OpCodes.Stloc_0)
                });
            }
            return code;
        }

        private static AssetData ResolveCollectedAsset(AssetData asset) =>
            CollectCustomDependencies.Value && asset != null ? PreferSavedAsset(asset) : asset;

        internal static readonly System.Threading.AsyncLocal<PackageRules> ActiveRules = new System.Threading.AsyncLocal<PackageRules>();

        private static bool HasRule(AssetData asset) =>
            ActiveRules.Value?.Contains(asset.id.guid.ToString()) == true;

        private static SourceMeta GetCollectedMeta(AssetData asset)
        {
            var meta = asset.GetMeta();
            if (CollectCustomDependencies.Value &&
                (asset.database is AssetDatabase<User> || HasRule(asset) || LocalProjectMods.Value?.Contains(meta.platformID) == true))
                meta.platformID = null;
            return meta;
        }

        private static bool IsCollectedSource(AssetData asset) =>
            asset.database is AssetDatabase<User> ||
            (CollectCustomDependencies.Value && !(asset is LocaleAsset) &&
                (IsCustomSource(asset.database) || IsLocalProjectAsset(asset) || HasRule(asset)));

        internal static bool IsLocalProjectAsset(AssetData asset) =>
            asset.database is AssetDatabase<ParadoxMods> &&
            LocalProjectMods.Value?.Contains(asset.GetMeta().platformID) == true;

        private static IEnumerable<CodeInstruction> KeepFilterMembershipForwardOnly(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var sites = code.Where(instruction => instruction.opcode == OpCodes.Isinst &&
                Equals(instruction.operand, typeof(Game.Prefabs.AssetPackPrefab))).ToArray();
            if (sites.Length == 1)
            {
                sites[0].opcode = OpCodes.Call;
                sites[0].operand = AccessTools.DeclaredMethod(typeof(PackagePanelAppend), nameof(FilterForReverseCollection));
            }
            return code;
        }

        private static Game.Prefabs.AssetPackPrefab FilterForReverseCollection(Game.Prefabs.PrefabBase prefab) =>
            CollectCustomDependencies.Value ? null : prefab as Game.Prefabs.AssetPackPrefab;

        // Native backup projects the same array twice (asset paths and CID paths).
        // Leave the shared build closure intact for prefab resaving and conversion.
        private static IEnumerable<CodeInstruction> FilterBackupInputs(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var reads = code.FindAll(i => i.opcode == OpCodes.Ldfld &&
                i.operand is System.Reflection.FieldInfo field && field.Name == "assets" && field.FieldType == typeof(AssetData[]));
            if (reads.Count != 2) return code;
            foreach (var read in reads)
                code.Insert(code.IndexOf(read) + 1, new CodeInstruction(OpCodes.Call,
                    AccessTools.DeclaredMethod(typeof(PackageConversion), nameof(PackageConversion.BackupInputs))));
            BackupFilterAvailable = true;
            return code;
        }

        internal static bool BackupFilterAvailable { get; private set; }

        private static bool AllowCreateBackup() => !SkipCreateBackup.Value;

        private static bool StageCreatedPackage(ILocalAssetDatabase __0, AssetDataPath __1, ILocalAssetDatabase __2,
            ref PackageAsset __result)
        {
            var output = CreateOutput.Value;
            if (output == null || !ReferenceEquals(__0, AssetDatabase.packages)) return true;
            // Native package writes resolve the filename through the package ID. Use a fresh ID in a private database.
            __result = output.AddAsset<PackageAsset, ILocalAssetDatabase>(__1, __2, Hash128.Parse(Guid.NewGuid().ToString("N")));
            return false;
        }

        internal static string AppendAssets(AssetData[] assets, string target, string backup, string destination,
            System.Collections.Generic.IEnumerable<string> mods, System.Collections.Generic.IEnumerable<string> dlcs,
            Action<string, double> progress = null, bool saveBackup = true, bool requireEmbeddedCustom = false,
            bool isolateArchivePaths = false, PackageRules rules = null, PackageOperation operation = null)
        {
            var requiredMods = new HashSet<string>(mods ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            return PackageUpdate.Append(target,
                file => WriteIncoming(file, assets, progress, isolateArchivePaths),
                id => !requireEmbeddedCustom
                    ? AssetDatabase.global.TryGetAsset(Hash128.Parse(id), out IAssetData _)
                    : rules?.External.Contains(id) == true || PackageWorkspace.IsValidExternal(Hash128.Parse(id), requiredMods),
                requiredMods, dlcs, backup, destination, progress, saveBackup, operation);
        }

        private static void WriteIncoming(string file, AssetData[] assets, Action<string, double> progress, bool isolateArchivePaths)
        {
            if (assets.Select(asset => asset.id.guid).Distinct().Count() != assets.Length)
                throw new InvalidDataException("The selected assets contain duplicate IDs.");
            var policy = (IPathEscapePolicy)AccessTools.Field(typeof(FileSystemDataSource), "kPathEscapePolicy").GetValue(null);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var stream = File.Open(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var writer = new ZipOutputStream(stream))
            {
                for (int index = 0; index < assets.Length; index++)
                {
                    var asset = assets[index];
                    var meta = asset.GetMeta();
                    // Paradox Mods can report the pack title as the display name for every asset.
                    var name = AssetDataPath.Create(meta.subPath, meta.fileName + meta.extension, true, EscapeStrategy.Filename).ToPath(policy);
                    if (isolateArchivePaths) name = asset.id.guid + "/" + name;
                    if (!paths.Add(name) || !paths.Add(name + ".cid"))
                        throw new InvalidDataException("The selected assets share an archive path: " + name);
                    using (var data = asset.GetReadStream())
                    {
                        writer.PutNextEntry(new ZipEntry(name) { CompressionMethod = CompressionMethod.Stored, IsUnicodeText = true, Size = data.Length });
                        data.CopyTo(writer);
                        writer.CloseEntry();
                    }
                    var id = System.Text.Encoding.ASCII.GetBytes(asset.id.guid.ToString());
                    writer.PutNextEntry(new ZipEntry(name + ".cid") { CompressionMethod = CompressionMethod.Stored, IsUnicodeText = true, Size = id.Length });
                    writer.Write(id, 0, id.Length);
                    writer.CloseEntry();
                    if (index % 16 == 0)
                        progress?.Invoke($"Staging selected assets and dependencies ({index + 1}/{assets.Length})",
                            .02 + .10 * (index + 1) / assets.Length);
                }
                progress?.Invoke("Writing the staged assets", .14);
            }
        }

        public void Dispose() => harmony.UnpatchAll(harmony.Id);
    }
}
