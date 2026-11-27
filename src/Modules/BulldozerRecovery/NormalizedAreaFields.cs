using System;
using System.Collections.Generic;
using MW.EditorTools.History;

namespace MW.EditorTools.Modules.BulldozerRecovery {
    internal static class NormalizedAreaFields {
        // Call only after the retained live companions have matched their
        // before-images across the native stability window.
        internal static void Apply(Dictionary<string,PrefabSnapshot> before,Dictionary<string,PrefabSnapshot> after,Action<string,PrefabSnapshot> replace,bool retainAreas=false) {
            const string areas="ObjectSubAreas.m_SubAreas";
            if(retainAreas&&before.ContainsKey(areas)&&after.TryGetValue(areas,out var areaImage))replace(areas,areaImage);
            foreach(var key in new[]{"ObjectSubNets.m_SubNets","EffectSource.m_Effects"})
                if(before.ContainsKey(key)&&after.TryGetValue(key,out var value))replace(key,value);
        }
    }
}
