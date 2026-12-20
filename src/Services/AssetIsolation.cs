using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;

namespace MW.EditorTools.Services
{
    internal static class AssetIsolation
    {
        private static Process helper;
        private static string ticket, pending;

        internal static string Handle(string command)
        {
            try
            {
                return Request(Colossal.PSI.Environment.EnvPath.kUserDataPath, command);
            }
            catch (Exception error)
            {
                return JsonConvert.SerializeObject(new { error = error.Message });
            }
        }

        private static string Request(string data, string command)
        {
            var store = Isolation.StoragePaths.ForRoot(data);
            var active = Path.Combine(store, "Active");
            var report = Path.Combine(store, "last-result.txt");
            foreach (var folder in new[] {store,active})
                if (Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Asset storage cannot be a linked folder.");
            var isolated = Directory.Exists(active);
            if (helper != null && (command == "cancel" || helper.HasExited))
            {
                File.Delete(ticket);
                helper.Dispose();
                helper = null;
                pending = null;
                if (command != "cancel") throw new IOException("The switch helper stopped. Please retry.");
            }
            if (command == "isolate" || command == "restore")
            {
                if (helper != null || isolated != (command == "restore"))
                    throw new InvalidOperationException("Switch state changed. Refresh before continuing.");
                Directory.CreateDirectory(store);
                var exe = Path.Combine(store, "MWAssetSwitch.exe");
                var key = Guid.NewGuid().ToString("N");
                ticket = Path.Combine(store, key + ".pending");
                using (var resource = typeof(AssetIsolation).Assembly.GetManifestResourceStream("MWAssetSwitch.exe"))
                {
                    if (resource == null) throw new IOException("Switch helper missing.");
                    var temp = Path.Combine(store, key + ".tmp");
                    using (var output = new FileStream(temp, FileMode.CreateNew)) resource.CopyTo(output);
                    if (File.Exists(exe)) File.Replace(temp, exe, null);
                    else File.Move(temp, exe);
                }
                using (File.Open(ticket, FileMode.CreateNew)) { }
                try
                {
                    helper = Process.Start(new ProcessStartInfo(exe, Process.GetCurrentProcess().Id + " " + command + " " + key)
                        { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = store });
                    if (helper == null) throw new IOException("Could not start the switch helper.");
                    pending = command;
                }
                catch { File.Delete(ticket); throw; }
            }
            return JsonConvert.SerializeObject(new {
                isolated, pending, store,
                interrupted = isolated && !File.Exists(Path.Combine(active, "isolated")),
                message = File.Exists(report) ? File.ReadAllText(report) : null
            });
        }
    }
}
