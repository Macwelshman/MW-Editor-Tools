using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MW.EditorTools.Isolation
{
    // Avoid Framework Process.GetProcessById / GetProcessesByName. A failed
    // process enumeration must never be treated as permission to move files.
    internal static class GameProcess
    {
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern SafeFileHandle OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(SafeFileHandle process, uint flags, StringBuilder path, ref int length);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern uint WaitForSingleObject(SafeFileHandle process, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint pid);
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Entry
        {
            public uint size, usage, pid;
            public UIntPtr heap;
            public uint module, threads, parent;
            public int priority;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string name;
        }
        [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
        static extern bool Process32FirstW(SafeFileHandle snapshot, ref Entry entry);
        [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
        static extern bool Process32NextW(SafeFileHandle snapshot, ref Entry entry);

        internal static bool Running()
        {
            using (var snapshot = CreateToolhelp32Snapshot(2, 0)) // TH32CS_SNAPPROCESS
            {
                if (snapshot.IsInvalid) throw new Win32Exception();
                var item = new Entry { size = (uint)Marshal.SizeOf(typeof(Entry)) };
                if (!Process32FirstW(snapshot, ref item)) throw new Win32Exception();
                do
                {
                    if (string.Equals(item.name, "Cities2.exe", StringComparison.OrdinalIgnoreCase)) return true;
                } while (Process32NextW(snapshot, ref item));
                int error = Marshal.GetLastWin32Error();
                if (error != 18) throw new Win32Exception(error); // ERROR_NO_MORE_FILES
                return false;
            }
        }

        internal static bool Wait(int pid, string ticket)
        {
            using (var game = OpenProcess(0x100000 | 0x1000, false, pid)) // SYNCHRONIZE | QUERY_LIMITED_INFORMATION
            {
                if (game.IsInvalid)
                {
                    int error = Marshal.GetLastWin32Error();
                    // The game may have exited before the helper started.
                    if (error == 87 && !Running()) return File.Exists(ticket);
                    throw new Win32Exception(error);
                }
                int length = 32768;
                var image = new StringBuilder(length);
                if (!QueryFullProcessImageName(game, 0, image, ref length)) throw new Win32Exception();
                if (!string.Equals(Path.GetFileName(image.ToString()), "Cities2.exe", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The process ID belongs to a different program.");
                while (File.Exists(ticket))
                {
                    uint result = WaitForSingleObject(game, 500);
                    if (result == 0) return File.Exists(ticket);
                    if (result != 258) throw new Win32Exception(); // WAIT_TIMEOUT
                }
                return false;
            }
        }
    }
}
