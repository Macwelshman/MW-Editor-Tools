using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using Colossal.IO.AssetDatabase;
using HarmonyLib;

namespace MW.EditorTools.Modules.PackageAppend
{
    // Preserve native prefab serialization and mid-mip generation. Only the
    // intervening conversion pass needs a reduced set of staged surfaces.
    internal sealed class PackageConversion
    {
        internal static readonly AsyncLocal<PackageConversion> Current = new AsyncLocal<PackageConversion>();
        internal static AssetData[] BackupInputs(AssetData[] assets)
        {
            var context = Current.Value;
            if (context == null || context.rules.External.Count == 0) return assets;
            // External already excludes textures referenced by retained materials.
            return assets.Where(asset => !context.rules.External.Contains(asset.id.guid.ToString())).ToArray();
        }

        private readonly PackageRules rules;
        private readonly PackageOperation operation;
        private readonly Action<string,double> progress;
        private MaterialBatch<SurfaceAsset> batch;

        internal PackageConversion(PackageRules rules, PackageOperation operation, Action<string,double> progress)
        {
            this.rules = rules;
            this.operation = operation;
            this.progress = progress;
        }

        internal static IEnumerable<CodeInstruction> Optimize(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int collect = code.FindIndex(c => c.operand is MethodInfo m && m.Name == "ToList" &&
                m.ReturnType == typeof(List<SurfaceAsset>));
            int convert = code.FindIndex(c => c.operand is MethodInfo m && m.Name == "ConvertSurfacesToVT");
            int cache = code.FindIndex(c => c.operand is MethodInfo m && m.Name == "BuildMidMipsCache");
            int arguments = convert - 8;
            if (collect < 0 || arguments <= collect || cache <= convert ||
                code[arguments].opcode != OpCodes.Ldloc_3 || code[arguments+1].opcode != OpCodes.Ldloc_3 ||
                code[collect+1].opcode != OpCodes.Stloc_3 || code[convert+1].opcode != OpCodes.Ldloc_3)
                return code;
            code.InsertRange(convert+1, new[] {
                new CodeInstruction(OpCodes.Ldloc_3),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(PackageConversion), nameof(Complete)))
            });
            // ConvertSurfacesToVT(surfacesToConvert, allSurfaces, ...): the second
            // argument controls the choice of shared VT textures vs a private VT surface.
            code.Insert(arguments+2, new CodeInstruction(OpCodes.Call,
                AccessTools.DeclaredMethod(typeof(PackageConversion), nameof(ReferenceInputs))));
            code.InsertRange(collect+1, new[] {
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(PackageConversion), nameof(Prepare)))
            });
            return code;
        }

        private static List<SurfaceAsset> ReferenceInputs(List<SurfaceAsset> surfaces)
        {
            var plan = Current.Value?.batch;
            return plan != null && ReferenceEquals(surfaces, plan.Unique) ? plan.Retained : surfaces;
        }

        private static List<SurfaceAsset> Prepare(List<SurfaceAsset> surfaces, ILocalAssetDatabase db)
        {
            var context = Current.Value;
            if (context == null || PackagePanelAppend.CreateOutput.Value == null ||
                !(db is AssetDatabase<Colossal.IO.AssetDatabase.Game>) ||
                !Guid.TryParseExact(Path.GetFileName(db.rootPath).Split('_').Last(), "N", out _) ||
                db.rootPath.IndexOf("_staging_", StringComparison.OrdinalIgnoreCase) < 0 ||
                surfaces.Any(s => !ReferenceEquals(s.database, db))) return surfaces;
            var plan = new MaterialBatch<SurfaceAsset>();
            foreach (var surface in surfaces)
            {
                context.operation.Check();
                plan.Add(surface, context.rules.External.Contains(surface.id.guid.ToString()), s => s.GetReadStream());
            }
            context.batch = plan;
            var message = $"Converting {plan.Unique.Count} unique materials, reusing {plan.Retained.Count-plan.Unique.Count}, skipping {plan.Skipped} external";
            Mod.Log.Info(message);
            context.progress(message, .66);
            return plan.Unique;
        }

        private static void Complete(List<SurfaceAsset> surfaces)
        {
            var context = Current.Value;
            var plan = context?.batch;
            if (plan == null || !ReferenceEquals(surfaces, plan.Unique)) return;
            foreach (var group in plan.Copies)
            {
                context.operation.Check();
                byte[] converted;
                using (var stream = group.Key.GetReadStream()) converted = MaterialBatch<SurfaceAsset>.Read(stream);
                foreach (var copy in group.Value)
                {
                    using (var stream = copy.GetReadStream())
                        if (MaterialBatch<SurfaceAsset>.Read(stream).SequenceEqual(converted)) continue;
                    if (copy.isDataLoaded) throw new InvalidDataException("Staged material still in use: " + copy.name);
                    using (var stream = copy.GetWriteStream()) stream.Write(converted, 0, converted.Length);
                    using (var stream = copy.GetReadStream())
                        if (!MaterialBatch<SurfaceAsset>.Read(stream).SequenceEqual(converted))
                            throw new InvalidDataException("Staged material verification failed: " + copy.name);
                }
            }
            // Each original material ID must still receive its own streaming cache entry.
            surfaces.Clear();
            surfaces.AddRange(plan.Retained);
            context.progress("Building texture cache", .67);
        }
    }
}
