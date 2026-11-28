using System;
using System.Collections.Generic;
using System.Linq;
using Game.UI.Editor;
using HarmonyLib;
using MW.EditorTools.Settings;

namespace MW.EditorTools.Services
{
    internal sealed class StickyAssetBrowser : IDisposable
    {
        private const string PatchId = "MW.EditorTools.StickyAssetBrowser";
        private readonly Harmony harmony = new Harmony(PatchId);
        private static EditorToolsSettings settings;

        internal StickyAssetBrowser(EditorToolsSettings options)
        {
            var panel = typeof(PrefabToolPanelSystem);
            if (panel.Module.ModuleVersionId != VerifiedGameBuild.Beta170Game)
                throw new NotSupportedException("Sticky Browser has not been verified on this game build.");
            var hierarchy = AccessTools.DeclaredMethod(panel, "GetHierarchy", Type.EmptyTypes);
            if (hierarchy?.ReturnType != typeof(IEnumerable<HierarchyItem<EditorAssetCategory>>) ||
                BrowserCategoryShortcuts.MenuField?.FieldType != typeof(HierarchyMenu<EditorAssetCategory>))
                throw new NotSupportedException("Asset Browser category contract changed.");

            settings = options;
            try { harmony.Patch(hierarchy, postfix: new HarmonyMethod(typeof(StickyAssetBrowser), nameof(RestoreCategories))); }
            catch { Dispose(); throw; }
        }

        private static void RestoreCategories(PrefabToolPanelSystem __instance,
            ref IEnumerable<HierarchyItem<EditorAssetCategory>> __result)
        {
            if (settings?.stickyBrowser != true || __result == null) return;
            try
            {
                var menu = (HierarchyMenu<EditorAssetCategory>)BrowserCategoryShortcuts.MenuField.GetValue(__instance);
                if (menu == null) return;
                var expanded = new HashSet<string>(menu.items.Where(item => item.m_Expanded && item.m_Data != null)
                    .Select(item => item.m_Data.path), StringComparer.Ordinal);
                var selected = menu.GetSelectedItem(out var category) ? category?.path : null;
                if (expanded.Count == 0 && selected == null) return;

                var items = __result.ToArray();
                bool restoreSelection = selected != null &&
                    items.Count(item => item.m_Selectable && item.m_Data?.path == selected) == 1;
                for (int i = 0; i < items.Length; i++)
                {
                    var path = items[i].m_Data?.path;
                    if (items[i].m_Expandable && path != null)
                        items[i].m_Expanded = expanded.Contains(path) ||
                            (restoreSelection && BrowserCategoryShortcuts.IsAncestor(path, selected));
                    if (restoreSelection)
                        items[i].m_Selected = items[i].m_Selectable && path == selected;
                }
                __result = items;
            }
            catch (Exception error) { Mod.Log.Warn("Sticky Browser could not restore categories: " + error.Message); }
        }

        public void Dispose()
        {
            settings = null;
            harmony.UnpatchAll(PatchId);
        }
    }
}
