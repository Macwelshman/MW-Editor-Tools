using System;
using System.IO;
using System.Windows.Forms;

namespace MW.EditorTools.Isolation
{
    static class Switch
    {
        [STAThread]
        static int Main(string[] args)
        {
            var store = AppDomain.CurrentDomain.BaseDirectory;
            var result = Path.Combine(store, "last-result.txt");
            try
            {
                var root = StoragePaths.ForHelper(store);
                bool manual = args.Length == 0;
                bool isolate = false;
                if (manual)
                {
                    if (!Directory.Exists(Path.Combine(store,"Active")) ||
                        MessageBox.Show("Restore original local assets? Any test files will be kept separately.",
                            "MW Editor Tools", MessageBoxButtons.YesNo) != DialogResult.Yes) return 0;
                }
                else
                {
                    if (args.Length != 3 || (args[1] != "isolate" && args[1] != "restore")) return 1;
                    isolate = args[1] == "isolate";
                    var ticket = Path.Combine(store, Guid.ParseExact(args[2],"N").ToString("N") + ".pending");
                    try { if (!GameProcess.Wait(int.Parse(args[0]), ticket)) return 0; }
                    finally { File.Delete(ticket); }
                }
                var folders = new LocalFolders(root, GameProcess.Running);
                string message;
                if (isolate)
                {
                    folders.Isolate();
                    message = "Local imports and packages are isolated.";
                }
                else
                {
                    var test = folders.Restore();
                    message = "Original folders restored." + (test == null ? "" : " Test files saved in " + test);
                }
                File.WriteAllText(result, message);
                if (manual) MessageBox.Show(message,"MW Editor Tools");
                return 0;
            }
            catch (Exception error)
            {
                var message = "Asset switch failed. " + error.Message;
                try { File.WriteAllText(result, message); } catch (IOException) { }
                MessageBox.Show(message, "MW Editor Tools");
                return 1;
            }
        }
    }
}
