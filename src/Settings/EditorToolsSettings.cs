using System;
using System.IO;
using System.Globalization;
using UnityEngine;

namespace MW.EditorTools.Settings
{
    [Serializable]
    public sealed class EditorToolsSettings
    {
        public bool confirmation = true, recovery = true, shortcuts = true;
        public bool inspectorControls = true;
        public int historyDepth = 20;
        public string undoKey = "Z", redoKey = "Z";
        public int undoModifiers = 1, redoModifiers = 3;
        public bool hideUIShortcut = true;
        public string hideUIKey = "BACKQUOTE";
        public int hideUIModifiers = 0;
        public bool browserShortcuts, stickyBrowser;
        public bool findShortcut = true;
        public string findKey = "S";
        public int findModifiers = 3;
        public string buildingsKey="B", propsKey="D", foliageKey="F", areasKey="A", effectsKey="E", surfacesKey="S", lightsKey="L";
        public int buildingsModifiers=4, propsModifiers=4, foliageModifiers=4, areasModifiers=4, effectsModifiers=4, surfacesModifiers=4, lightsModifiers=4;
        internal static readonly string[] BrowserCategories={"Buildings","Props","Foliage","Areas","Effects","Surfaces","Lights"};
        internal static readonly string[] BrowserDefaultKeys={"B","D","F","A","E","S","L"};
        internal string BrowserKey(int i)=>i switch {0=>buildingsKey,1=>propsKey,2=>foliageKey,3=>areasKey,4=>effectsKey,5=>surfacesKey,6=>lightsKey,_=>throw new ArgumentOutOfRangeException(nameof(i))};
        internal int BrowserModifiers(int i)=>i switch {0=>buildingsModifiers,1=>propsModifiers,2=>foliageModifiers,3=>areasModifiers,4=>effectsModifiers,5=>surfacesModifiers,6=>lightsModifiers,_=>throw new ArgumentOutOfRangeException(nameof(i))};
        internal bool BrowserConflict(string key,int modifiers,int self=-1,bool isFind=false) {
            if(hideUIShortcut && hideUIKey==key && hideUIModifiers==modifiers)return true;
            if(!isFind && MatchesFind(key,modifiers))return true;
            if(isFind && IsClipboardShortcut(key,modifiers))return true;
            if((self>=0 || isFind) && shortcuts && ((undoKey==key&&undoModifiers==modifiers)||(redoKey==key&&redoModifiers==modifiers)))return true;
            if(browserShortcuts)for(int i=0;i<BrowserCategories.Length;i++)
                if(i!=self&&BrowserKey(i)==key&&BrowserModifiers(i)==modifiers)return true;
            return false;
        }
        private bool MatchesFind(string key,int modifiers) => findShortcut && findKey==key && findModifiers==modifiers;
        private static bool IsClipboardShortcut(string key,int modifiers) =>
            (modifiers==1 && (key=="C"||key=="V")) || (modifiers==3 && key=="V");
        internal void SetBrowserShortcut(int i,string key,int mask) {
            switch(i) {
                case 0: buildingsKey=key;buildingsModifiers=mask;break;
                case 1: propsKey=key;propsModifiers=mask;break;
                case 2: foliageKey=key;foliageModifiers=mask;break;
                case 3: areasKey=key;areasModifiers=mask;break;
                case 4: effectsKey=key;effectsModifiers=mask;break;
                case 5: surfacesKey=key;surfacesModifiers=mask;break;
                case 6: lightsKey=key;lightsModifiers=mask;break;
            }
        }
        public float windowX = .4f, windowY = .18f;

        internal static string FilePath => Path.Combine(Application.persistentDataPath, "MWEditorTools-settings.json");
        internal static EditorToolsSettings Load()
        {
            try
            {
                var json = File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;
                var settings = json != null ? JsonUtility.FromJson<EditorToolsSettings>(json) : new EditorToolsSettings();
                if (settings != null && json != null) settings.MigrateModifiers(json);
                settings = settings ?? new EditorToolsSettings(); settings.Normalize(); return settings;
            }
            catch (Exception error) { Mod.Log.Warn("Settings could not be loaded: " + error.Message); return new EditorToolsSettings(); }
        }
        internal bool HideUIConflict() {
            if(shortcuts && undoKey==hideUIKey && undoModifiers==hideUIModifiers)return true;
            if(browserShortcuts)for(int i=0;i<BrowserCategories.Length;i++)
                if(BrowserKey(i)==hideUIKey&&BrowserModifiers(i)==hideUIModifiers)return true;
            return MatchesFind(hideUIKey,hideUIModifiers) || IsClipboardShortcut(hideUIKey,hideUIModifiers);
        }
        public void Normalize()
        {
            string hideKey; hideUIKey=ShortcutKey.TryNormalize(hideUIKey,out hideKey)?hideKey:"BACKQUOTE";
            if(hideUIModifiers<0||hideUIModifiers>15)hideUIModifiers=0;
            findKey=ShortcutKey.TryNormalize(findKey,out var normalizedFindKey)?normalizedFindKey:"S";
            if(findModifiers<0||findModifiers>15)findModifiers=3;
            historyDepth = Math.Max(20, Math.Min(50, historyDepth));
            undoKey = NormalizeKey(undoKey); redoKey = NormalizeKey(redoKey);
            for(int i=0;i<BrowserCategories.Length;i++) {
                string key;var mask=BrowserModifiers(i);
                SetBrowserShortcut(i,TryLetter(BrowserKey(i),out key)?key:BrowserDefaultKeys[i],mask>=0&&mask<=15?mask:4);
            }
            if (undoModifiers < 0 || undoModifiers > 15) undoModifiers = 1;
            if (redoModifiers < 0 || redoModifiers > 15) redoModifiers = 3;
            windowX = Position(windowX, .4f); windowY = Position(windowY, .18f);
        }
        internal static string NormalizeKey(string key) => !string.IsNullOrEmpty(key) && key.Length == 1 &&
            char.ToUpperInvariant(key[0]) >= 'A' && char.ToUpperInvariant(key[0]) <= 'Z' ? key.ToUpperInvariant() : "Z";
        private static float Position(float value, float fallback) => float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(0, Math.Min(1, value));
        internal void Save()
        {
            Normalize();
            try
            {
                var temporary = FilePath + ".tmp";
                File.WriteAllText(temporary, ToJson());
                if (File.Exists(FilePath)) File.Replace(temporary, FilePath, null);
                else File.Move(temporary, FilePath);
            }
            catch (Exception error) { Mod.Log.Warn("Settings could not be saved: " + error.Message); }
        }
        // Explicit scalar contract: Unity's runtime serializer omitted this nested
        // settings object from the UI state on the user's installed game build.
        internal string ToJson()
        {
            Normalize();
            return "{\"confirmation\":" + BooleanJson(confirmation) +
                ",\"recovery\":" + BooleanJson(recovery) +
                ",\"shortcuts\":" + BooleanJson(shortcuts) +
                BrowserJson() +
                ",\"hideUIShortcut\":" + BooleanJson(hideUIShortcut) +
                ",\"hideUIKey\":\"" + hideUIKey + "\",\"hideUIModifiers\":" + hideUIModifiers.ToString(CultureInfo.InvariantCulture) +
                ",\"inspectorControls\":" + BooleanJson(inspectorControls) +
                ",\"historyDepth\":" + historyDepth.ToString(CultureInfo.InvariantCulture) +
                ",\"undoKey\":\"" + undoKey + "\",\"redoKey\":\"" + redoKey +
                "\",\"undoModifiers\":" + undoModifiers.ToString(CultureInfo.InvariantCulture) +
                ",\"redoModifiers\":" + redoModifiers.ToString(CultureInfo.InvariantCulture) +
                ",\"windowX\":" + windowX.ToString("R", CultureInfo.InvariantCulture) +
                ",\"windowY\":" + windowY.ToString("R", CultureInfo.InvariantCulture) + "}";
        }
        private static string BooleanJson(bool value) => value ? "true" : "false";
        private string BrowserJson() {
            var json=",\"browserShortcuts\":"+BooleanJson(browserShortcuts)+",\"stickyBrowser\":"+BooleanJson(stickyBrowser);
            json+=",\"findBindingVersion\":1,\"findShortcut\":"+BooleanJson(findShortcut)+",\"findKey\":\""+findKey+"\",\"findModifiers\":"+findModifiers.ToString(CultureInfo.InvariantCulture);
            for(int i=0;i<BrowserCategories.Length;i++) {
                var name=BrowserCategories[i].ToLowerInvariant();
                json+=",\""+name+"Key\":\""+BrowserKey(i)+"\",\""+name+"Modifiers\":"+BrowserModifiers(i).ToString(CultureInfo.InvariantCulture);
            }
            return json;
        }
        internal void MigrateModifiers(string json)
        {
            if(json.IndexOf("\"hideUIShortcut\"",StringComparison.Ordinal)<0)hideUIShortcut=true;
            if(json.IndexOf("\"hideUIKey\"",StringComparison.Ordinal)<0)hideUIKey="BACKQUOTE";
            if(json.IndexOf("\"hideUIModifiers\"",StringComparison.Ordinal)<0)hideUIModifiers=0;
            if(json.IndexOf("\"findShortcut\"",StringComparison.Ordinal)<0)findShortcut=true;
            if(json.IndexOf("\"findKey\"",StringComparison.Ordinal)<0)findKey="S";
            if(json.IndexOf("\"findModifiers\"",StringComparison.Ordinal)<0)findModifiers=3;
            if(json.IndexOf("\"findBindingVersion\"",StringComparison.Ordinal)<0 &&
                string.Equals(findKey,"F",StringComparison.OrdinalIgnoreCase) && findModifiers==3)findKey="S";
            if(hideUIKey=="H"&&hideUIModifiers==1){hideUIKey="BACKQUOTE";hideUIModifiers=0;}
            if (json.IndexOf("\"undoModifiers\"", StringComparison.Ordinal) < 0) undoModifiers = 1;
            if (json.IndexOf("\"redoModifiers\"", StringComparison.Ordinal) < 0) redoModifiers = 3;
            for(int i=0;i<BrowserCategories.Length;i++) {
                var name=BrowserCategories[i].ToLowerInvariant();
                if(json.IndexOf("\""+name+"Key\"",StringComparison.Ordinal)<0 || (i<6 && BrowserModifiers(i)==5 && BrowserKey(i)==(i==1?"P":BrowserDefaultKeys[i]))) SetBrowserShortcut(i,BrowserDefaultKeys[i],4);
            }
        }
        internal bool ApplyOptions(bool enabled, string limit, string undo, string redo)
        {
            int depth;
            bool clear = false;
            if (int.TryParse(limit, NumberStyles.Integer, CultureInfo.InvariantCulture, out depth) && depth >= 20 && depth <= 50)
            { clear = depth != historyDepth; historyDepth = depth; }
            shortcuts = enabled;
            string key;
            if (TryLetter(undo, out key)) undoKey = key;
            if (TryLetter(redo, out key)) redoKey = key;
            return clear;
        }
        private static bool TryLetter(string value, out string key)
        {
            key = (value ?? "").Trim().ToUpperInvariant();
            return key.Length == 1 && key[0] >= 'A' && key[0] <= 'Z';
        }
    }
}

