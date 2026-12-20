using System;
using System.IO;
using MW.EditorTools.Isolation;

class Tests
{
    static void Assert(bool ok) { if (!ok) throw new Exception("Unexpected folder state"); }
    static void Refused(Action work)
    {
        try { work(); }
        catch (IOException) { return; }
        throw new Exception("Expected refusal");
    }
    static void Main()
    {
        var parent = Path.Combine(Path.GetTempPath(), "MW-test-" + Guid.NewGuid().ToString("N"));
        var game = Path.Combine(parent,"Fixture");
        var store = StoragePaths.ForRoot(game);
        Assert(StoragePaths.ForHelper(store + Path.DirectorySeparatorChar) == game);
        var standard = Path.Combine(parent,"Cities Skylines II");
        Assert(StoragePaths.ForRoot(standard) == Path.Combine(parent,"MW Local Asset Storage"));
        Assert(StoragePaths.ForHelper(StoragePaths.ForRoot(standard)) == standard);
        var other = Path.Combine(parent,"Málaga 測試");
        Assert(StoragePaths.ForHelper(StoragePaths.ForRoot(other)) == other);
        Assert(StoragePaths.ForRoot(other) != store);
        var active = Path.Combine(store,"Active");
        var imports = Path.Combine(game,"ImportedData");
        var packages = Path.Combine(game,".packages");
        var busy = true;
        var switcher = new LocalFolders(game, () => busy);
        try
        {
            foreach (var n in new[]{"ImportedData",".packages",".cache","Saves","Mods"})
            {
                var dir = Directory.CreateDirectory(Path.Combine(game,n)).FullName;
                File.WriteAllText(Path.Combine(dir,"example.cid"),n);
            }
            Refused(switcher.Isolate);
            busy=false;
            switcher.Isolate();
            Assert(!Directory.Exists(imports) && !Directory.Exists(packages));
            Refused(switcher.Isolate);
            foreach (var n in LocalFolders.Names)
            {
                var dir = Directory.CreateDirectory(Path.Combine(game,n)).FullName;
                File.WriteAllText(Path.Combine(dir,"example.cid"),"test");
            }
            busy=true;
            Refused(()=>switcher.Restore());
            busy=false;
            var test=switcher.Restore();
            foreach (var n in LocalFolders.Names)
                Assert(File.ReadAllText(Path.Combine(test,n,"example.cid"))=="test");
            // Interrupted after moving one of two originals.
            switcher.Isolate();
            Directory.Move(Path.Combine(active,".packages"), packages);
            switcher.Restore();
            foreach (var n in new[]{"ImportedData",".packages",".cache","Saves","Mods"})
                Assert(File.ReadAllText(Path.Combine(game,n,"example.cid"))==n);
            Directory.Move(packages,Path.Combine(parent,"aside"));
            switcher.Isolate();
            Directory.CreateDirectory(packages);
            test=switcher.Restore();
            Assert(!Directory.Exists(packages) && Directory.Exists(Path.Combine(test,".packages")));
            switcher.Isolate();
            Directory.Move(Path.Combine(active,"ImportedData"),Path.Combine(parent,"missing"));
            Directory.CreateDirectory(imports);
            Refused(()=>switcher.Restore());
            Assert(Directory.Exists(imports) && Directory.Exists(active));
            Console.WriteLine("Isolation, conflict preservation, restore, interruption and game guards passed.");
        }
        finally { if (Directory.Exists(parent)) Directory.Delete(parent,true); }
    }
}
