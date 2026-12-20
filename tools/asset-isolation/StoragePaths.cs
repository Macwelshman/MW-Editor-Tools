using System;
using System.IO;

namespace MW.EditorTools.Isolation
{
    // Keep existing standard installations recoverable. A custom data folder
    // gets a separate sibling on the same volume, outside the asset database.
    internal static class StoragePaths
    {
        const string DefaultRoot = "Cities Skylines II";
        const string DefaultStore = "MW Local Asset Storage";
        const string Suffix = " - MW Local Asset Storage";

        internal static string ForRoot(string path)
        {
            var root = new DirectoryInfo(path);
            if (root.Parent == null || root.Name.Equals(DefaultStore, StringComparison.OrdinalIgnoreCase) ||
                root.Name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Invalid game data directory.");
            return Path.Combine(root.Parent.FullName, root.Name.Equals(DefaultRoot, StringComparison.OrdinalIgnoreCase)
                ? DefaultStore : root.Name + Suffix);
        }

        internal static string ForHelper(string path)
        {
            var store = new DirectoryInfo(path);
            if (store.Parent == null) throw new IOException("Invalid storage directory.");
            string name;
            if (store.Name.Equals(DefaultStore, StringComparison.OrdinalIgnoreCase)) name = DefaultRoot;
            else if (store.Name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
                name = store.Name.Substring(0, store.Name.Length - Suffix.Length);
            else throw new IOException("Run the helper in its original storage folder.");
            var root = Path.Combine(store.Parent.FullName, name);
            if (!ForRoot(root).Equals(store.FullName.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Cannot match storage to the game data folder.");
            return root;
        }
    }
}
