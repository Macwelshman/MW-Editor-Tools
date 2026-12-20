using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MW.EditorTools.Isolation
{
    // Only the out-of-process helper moves directories. Never merge or overwrite a tree.
    internal sealed class LocalFolders
    {
        internal static readonly string[] Names = { "ImportedData", ".packages" };
        readonly string root, store, active;
        readonly Func<bool> running;
        internal LocalFolders(string root, Func<bool> running)
        {
            this.root = Path.GetFullPath(root);
            this.running = running;
            store = StoragePaths.ForRoot(this.root);
            active = Path.Combine(store, "Active");
        }

        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path, uint access, FileShare share, IntPtr security,
            FileMode mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
        [StructLayout(LayoutKind.Sequential)]
        struct Info
        {
            public uint attributes, creationLow, creationHigh, accessLow, accessHigh, writeLow, writeHigh,
                volume, sizeHigh, sizeLow, links, idHigh, idLow;
        }
        // A folder's volume and file ID survive a rename. Never mistake a test
        // folder for an original after an interrupted switch.
        static string Id(string path)
        {
            FileAttributes flags;
            try { flags = File.GetAttributes(path); }
            catch (FileNotFoundException) { return "-"; }
            catch (DirectoryNotFoundException) { return "-"; }
            if ((flags & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("Expected an ordinary folder at " + path);
            using (var h = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero,
                FileMode.Open, 0x02000000, IntPtr.Zero))
            {
                Info info;
                if (h.IsInvalid || !GetFileInformationByHandle(h, out info) || (info.idHigh | info.idLow) == 0)
                    throw new IOException("Cannot verify folder identity at " + path);
                return info.volume.ToString("x8") + info.idHigh.ToString("x8") + info.idLow.ToString("x8");
            }
        }

        void Check()
        {
            if (running()) throw new IOException("Cities II is running. Exit before switching assets.");
            if (Id(root) == "-") throw new IOException("Missing game data folder.");
            Id(store);
            Id(active);
        }

        void Move(string from, string to, string expected)
        {
            Check();
            if (expected == "-" || Id(from) != expected || Id(to) != "-")
                throw new IOException("Folder changed during switch. Check " + from);
            try { Directory.Move(from, to); }
            catch (IOException ex)
            {
                if ((ex.HResult & 0xffff) != 5 && (ex.HResult & 0xffff) != 32) throw;
                throw LockedFolder(from, ex);
            }
            catch (UnauthorizedAccessException ex) { throw LockedFolder(from, ex); }
        }

        static IOException LockedFolder(string path, Exception cause)
        {
            return new IOException("Windows blocked the move of " + path +
                ". Close Explorer tabs and apps using this folder or its subfolders, then retry. " +
                "If it still fails, check folder permissions.", cause);
        }

        string Unique(string prefix)
        {
            return Path.Combine(store, prefix + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff"));
        }

        internal void Isolate()
        {
            Check();
            if (Directory.Exists(active)) throw new IOException("Restore the previous session first.");
            var ids = Array.ConvertAll(Names, n => Id(Path.Combine(root, n)));
            if (Array.TrueForAll(ids, id => id == "-")) throw new IOException("No local asset folders found.");
            var stage = Unique("Preparing");
            Directory.CreateDirectory(stage);
            File.WriteAllLines(Path.Combine(stage, "originals.txt"), ids);
            Move(stage, active, Id(stage));
            try
            {
                for (int i=0; i<Names.Length; i++)
                    if (ids[i] != "-") Move(Path.Combine(root, Names[i]), Path.Combine(active, Names[i]), ids[i]);
                File.WriteAllText(Path.Combine(active, "isolated"), "1");
            }
            catch
            {
                Restore();
                throw;
            }
        }

        internal string Restore()
        {
            Check();
            var ids = File.ReadAllLines(Path.Combine(active, "originals.txt"));
            if (ids.Length != Names.Length || Array.TrueForAll(ids, id => id == "-"))
                throw new IOException("Invalid session record in " + active);
            var test = Unique("Test");
            for (int i=0; i<Names.Length; i++)
            {
                var saved = Id(Path.Combine(active, Names[i]));
                var live = Id(Path.Combine(root, Names[i]));
                if (saved != ids[i] && !(saved == "-" && live == ids[i]))
                    throw new IOException("Cannot identify original " + Names[i] + ". Check " + active);
            }
            File.Delete(Path.Combine(active, "isolated"));
            for (int i=0; i<Names.Length; i++)
            {
                var live = Path.Combine(root, Names[i]);
                var id = Id(live);
                if (id == ids[i]) continue;
                if (id != "-")
                {
                    Directory.CreateDirectory(test);
                    Move(live, Path.Combine(test, Names[i]), id);
                }
                if (ids[i] != "-") Move(Path.Combine(active, Names[i]), live, ids[i]);
            }
            Move(active, Unique("Restored"), Id(active));
            return Directory.Exists(test) ? test : null;
        }
    }
}
