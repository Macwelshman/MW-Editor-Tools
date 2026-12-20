using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using MW.EditorTools.Modules.PackageAppend;

{
    var batch = new MaterialBatch<int>();
    for (int i=0; i<7; i++)
    {
        batch.Add(i, i==6, id =>
        {
            if (id==6) throw new Exception("Read external material.");
            byte[] data = new byte[64];
            data[0]=1;
            if (id==2) data[55]=1;
            if (id==3 || id==4) data[6]=1;
            if (id==5) data[0]=2;
            return new MemoryStream(data);
        });
    }
    if (!batch.Unique.SequenceEqual(new[]{0,2,3,4,5}) || !batch.Retained.SequenceEqual(Enumerable.Range(0,6)) ||
        batch.Skipped!=1 || batch.Copies.Count!=1 || batch.Copies[0].Single()!=1)
        throw new Exception("Only identical source surfaces may share conversion.");
    Console.WriteLine("Material grouping, unknown formats, preconverted and external checks passed.");
}
const string asset = "a0000000000000000000000000000001";
const string pack = "b0000000000000000000000000000001";
var entries = new System.Collections.Generic.Dictionary<string, string>();
void Add(string name, string content) => entries.Add(name, content);
void Check(Func<string, bool> exists)
{
    using var stream = new MemoryStream();
    using (var writer = new ZipArchive(stream, ZipArchiveMode.Create, true))
        foreach (var entry in entries)
        {
            using var text = new StreamWriter(writer.CreateEntry(entry.Key).Open());
            text.Write(entry.Value);
        }
    stream.Position = 0;
    using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
    PackageValidation.Check(zip, exists);
}
void Reject(string expected)
{
    try { Check(_ => false); }
    catch (InvalidDataException error) when (error.Message.Contains(expected)) { return; }
    throw new Exception("Expected rejection for " + expected);
}
Add("House.Prefab", "{ \"m_Packs\": { \"$rcontent\": [$fstrref:\"CID:" + pack + "\"] } }");
var membership = "{ \"m_Packs\": { \"$rcontent\": [$fstrref:\"CID:" + pack +
    "\"] }, \"m_Icon\": \"assetdb://global/" + asset + "\", \"label\": \"CID:" + asset + "\" }";
if (string.Join(",", PackageValidation.References(membership)) != pack + "," + asset)
    throw new Exception("Dependency scanning must include prefab references and asset URIs.");
Add("House.Prefab.cid", asset);
Reject(pack);
Check(id => id == pack);
Add("Pack.Prefab", "{}");
Add("Pack.Prefab.cid", pack);
Check(_ => false);
Add("Duplicate.Prefab", "{}");
Add("Duplicate.Prefab.cid", asset);
Reject(asset);
Console.WriteLine("Package validation passed.");



var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "mw-package-test-" + Guid.NewGuid()));
try
{
    var target = Path.Combine(folder.FullName, "fixture.cok");
    void WriteArchive(string path, params (string name, string content)[] files)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, content) in files)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(content);
        }
    }

    WriteArchive(target, ("Old.Prefab", "{}"), ("Old.Prefab.cid", asset),
        ("package.deps", "{\"modDependencies\":[],\"dlcDependencies\":[],\"previews\":[]}"));
    var original = Convert.ToHexString(File.ReadAllBytes(target));
    void Unchanged()
    {
        if (Convert.ToHexString(File.ReadAllBytes(target)) != original || folder.GetFiles().Length != 1)
            throw new Exception("A failed update changed the original or left staging files.");
    }
    void RejectUpdate(Action<string> write)
    {
        try { PackageUpdate.Append(target, write, _ => false, Array.Empty<string>(), Array.Empty<string>()); }
        catch (InvalidDataException) { Unchanged(); return; }
        throw new Exception("Expected update rejection.");
    }
    RejectUpdate(file => WriteArchive(file, ("New.Prefab", "{}"), ("New.Prefab.cid", asset)));
    RejectUpdate(file => WriteArchive(file, ("New.Prefab", "{\"ref\":$fstrref:\"CID:" + asset.Replace('a', 'c') + "\"}"), ("New.Prefab.cid", pack)));
    foreach (var step in new[]{"Staging selected assets and dependencies","Writing archive entries","Saving the verified package"})
    {
        var op = new PackageOperation();
        try
        {
            PackageUpdate.Append(target, file => WriteArchive(file, ("New.Prefab", "{}"), ("New.Prefab.cid", pack)),
                _ => false, Array.Empty<string>(), Array.Empty<string>(), progress:(label,_)=>{if(label==step)op.Stop();},
                saveBackup:false, operation:op);
            throw new Exception("Stop ignored at " + step);
        }
        catch(OperationCanceledException) { Unchanged(); }
    }
    var committed = new PackageOperation();
    committed.Commit();
    if (committed.Stop() || committed.CanStop) throw new Exception("Stop accepted after commit.");
    Console.WriteLine("Stop during staging, archive writing and pre-commit passed.");
    var backupFolder = Directory.CreateDirectory(Path.Combine(folder.FullName, "backups"));
    File.WriteAllText(target + ".cid", asset);
    var progress = new System.Collections.Generic.List<(string stage, double fraction)>();
    var backup = PackageUpdate.Append(target,
        file => WriteArchive(file, ("New.Prefab", "{}"), ("New.Prefab.cid", pack)),
        _ => false, new[] { "159207" }, Array.Empty<string>(), backupFolder.FullName, progress: (label, percent) => progress.Add((label, percent)));
    if (!progress.Exists(update => update.stage == "Creating backup ZIP") ||
        progress[progress.Count - 1].stage != "Saving the verified package")
        throw new Exception("Append did not report its backup and save stages.");
    if (Path.GetDirectoryName(backup) != backupFolder.FullName || !backup.EndsWith(".backup.zip"))
        throw new Exception("Backup ZIP was not written to the chosen folder.");
    using (var backupZip = ZipFile.OpenRead(backup))
    {
        using var backupFile = backupZip.GetEntry("fixture.cok").Open();
        using var recovered = new MemoryStream();
        backupFile.CopyTo(recovered);
        if (Convert.ToHexString(recovered.ToArray()) != original)
            throw new Exception("Backup does not match the original.");
        using var sidecar = new StreamReader(backupZip.GetEntry("fixture.cok.cid").Open());
        if (sidecar.ReadToEnd() != asset) throw new Exception("Backup lost the original package ID.");
    }
    var namedOutput = Path.Combine(folder.FullName, "named.cok");
    var sourceBeforeCopy = Convert.ToHexString(File.ReadAllBytes(target));
    var namedBackup = PackageUpdate.Append(target,
        file => WriteArchive(file, ("New.Prefab", "{}"), ("New.Prefab.cid", pack)),
        _ => false, Array.Empty<string>(), Array.Empty<string>(), destination: namedOutput);
    if (!File.Exists(namedOutput) || !File.Exists(namedBackup) ||
        Convert.ToHexString(File.ReadAllBytes(target)) != sourceBeforeCopy)
        throw new Exception("Named append should preserve the source and create a backup.");
    var noBackupOutput = Path.Combine(folder.FullName, "no-backup.cok");
    var backupCount = Directory.GetFiles(folder.FullName, "*.backup.zip").Length;
    var skippedBackup = PackageUpdate.Append(target,
        file => WriteArchive(file, ("New.Prefab", "{}"), ("New.Prefab.cid", pack)),
        _ => false, Array.Empty<string>(), Array.Empty<string>(),
        Path.Combine(folder.FullName, "missing-backup-folder"), noBackupOutput, saveBackup:false);
    if (skippedBackup != string.Empty || !File.Exists(noBackupOutput) ||
        Directory.GetFiles(folder.FullName, "*.backup.zip").Length != backupCount)
        throw new Exception("An append with backups off should write the result without a ZIP.");
    using (var nativeArchive = new ICSharpCode.SharpZipLib.Zip.ZipFile(target))
        foreach (ICSharpCode.SharpZipLib.Zip.ZipEntry entry in nativeArchive)
            if (entry.CompressionMethod != ICSharpCode.SharpZipLib.Zip.CompressionMethod.Stored)
                throw new Exception("The native loader requires stored entries.");
    var supplier = Path.Combine(folder.FullName, "Props.cok");
    WriteArchive(supplier, ("Prop.Prefab","{}"), ("Prop.Prefab.cid",pack), ("package.deps","{}"));
    PackageRules Rules(string mode, string mod = null) => new PackageRules(new[] {
        new PackageRules.Rule { source = supplier, mode = mode, mod = mod }
    }, name => name, target);
    void MustFail(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Expected rejection.");
    }
    MustFail(()=>Rules("required"));
    MustFail(()=>Rules("required","xyz"));
    MustFail(()=>Rules("optional").Exclude(pack,"Prop",true));
    try
    {
        new PackageRules(new[]{new PackageRules.Rule{source=supplier,mode="optional"}}, name=>name, supplier.ToUpperInvariant());
        throw new Exception("Destination was accepted as its own dependency.");
    }
    catch (InvalidDataException e) when(e.Message=="The package you're creating cannot also be selected as a dependency.") { }
    var optional = Rules("optional");
    var required = Rules("required","159207");
    if (!optional.Exclude(pack,"Prop",false) || optional.Exclude(asset,"House",false) ||
        string.Join(",",optional.Required) != "" || Rules("embedded").Exclude(pack,"Prop",false) ||
        !required.Exclude(pack,"Prop",false) || string.Join(",",required.Required) != "159207")
        throw new Exception("Incorrect dependency treatment.");
    using (var zip = ZipFile.OpenRead(supplier))
        MustFail(()=>optional.Validate(zip,new System.Collections.Generic.HashSet<string>()));
    // Low-nibble-first IDs encode 16 bytes of A, B and C respectively.
    string Tid(string pair) => string.Concat(Enumerable.Repeat(pair, 16));
    var textureSupplier = Path.Combine(folder.FullName, "Materials.cok");
    WriteArchive(textureSupplier, ("Prop.Surface",""), ("Prop.Surface.cid",pack),
        ("Shared.Texture",""), ("Shared.Texture.cid",Tid("24")), ("package.deps","{}"));
    foreach (var mode in new[] { "required", "optional", "embedded" })
    {
        var treatment = new PackageRules(new[] { new PackageRules.Rule {source=textureSupplier,
            mode=mode,mod="159207"} }, n=>n,target);
        var external = treatment.Exclude(pack,"surface",false);
        // Source backups consume the external set before archive conversion and stripping.
        var sourceRules = new PackageRules(new[] { new PackageRules.Rule {source=textureSupplier,
            mode=mode,mod="159207"} }, n=>n,target);
        sourceRules.Exclude(pack,"surface",false);
        sourceRules.Exclude(Tid("24"),"shared",false);
        var sourceUsage = new TextureUsage(new[] { Tid("14"), Tid("24"), Tid("34") });
        sourceUsage.Material(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(new string('A',16) + new string('B',16))),external);
        sourceUsage.Material(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(new string('B',16) + new string('C',16))),false);
        foreach (var id in new[] { Tid("14"), Tid("24"), Tid("34") })
        {
            sourceRules.ClassifyTexture(id, sourceUsage);
            sourceRules.Exclude(id,"texture",false);
        }
        if (!sourceRules.External.SetEquals(external ? new[] { pack, Tid("14") } : Array.Empty<string>()))
            throw new Exception("Unsafe source backup filtering: " + mode);
        treatment.Exclude(Tid("24"),"shared",false);
        var test = Path.Combine(folder.FullName, mode+".cok");
        WriteArchive(test, ("Prop.Surface", "prefix" + new string('A',16) + new string('B',16)),
            ("Prop.Surface.cid",pack), ("House.Surface", new string('B',16) + new string('C',16)),
            ("House.Surface.cid",asset), ("Only.VTTexture","data"), ("Only.VTTexture.cid",Tid("14")),
            ("Shared.Texture","shared"), ("Shared.Texture.cid",Tid("24")),
            ("Local.Texture","local"), ("Local.Texture.cid",Tid("34")), ("package.deps","{}"));
        PackageUpdate.StripExternal(test,treatment);
        using var result = ZipFile.OpenRead(test);
        var ids = PackageValidation.Index(result);
        if (ids.ContainsKey(Tid("14")) == external || !ids.ContainsKey(Tid("24")) || !ids.ContainsKey(Tid("34")) ||
            treatment.External.Contains(Tid("24"))) throw new Exception("Unsafe material filtering: " + mode);
        treatment.Validate(result, treatment.Required.ToHashSet());
    }
    Console.WriteLine("Prop-only, shared and house-only texture checks passed.");
    var full = Path.Combine(folder.FullName,"full.cok");
    var houseData = "{ \"prop\": $fstrref:\"CID:" + pack + "\" }";
    WriteArchive(full, ("House.Prefab",houseData), ("House.Prefab.cid",asset),
        ("Prop.Prefab","{}"), ("Prop.Prefab.cid",pack), ("package.deps","{}"));
    PackageUpdate.StripExternal(full,optional);
    using (var trimmed = ZipFile.OpenRead(full))
    using (var reader = new StreamReader(trimmed.GetEntry("House.Prefab").Open()))
    {
        if (reader.ReadToEnd()!=houseData || trimmed.GetEntry("Prop.Prefab")!=null ||
            trimmed.GetEntry("Prop.Prefab.cid")!=null) throw new Exception("External stripping changed the house or retained the prop.");
        PackageValidation.Check(trimmed, optional.External.Contains);
    }
    Console.WriteLine("Post-build removal preserved the referencing prefab byte for byte.");
    var staged = Path.Combine(folder.FullName,"stage.cok");
    WriteArchive(staged, ("House.Prefab","{}"), ("House.Prefab.cid",asset), ("package.deps","{}"));
    File.WriteAllText(supplier+".cid",asset);
    var expected = PackageUpdate.Fingerprint(supplier);
    File.WriteAllText(supplier+".cid",pack);
    try { PackageUpdate.ReplaceVerified(supplier,staged,expected); throw new Exception("Stale confirmation accepted."); }
    catch (IOException) { }
    File.WriteAllText(supplier+".cid",asset);
    if (string.Join(",", optional.OptionalPackages) != supplier || required.OptionalPackages.Any())
        throw new Exception("Optional supplier list incorrect.");
    var catalog = new PackageCatalog();
    JArray Detect() => catalog.Find(folder.FullName, target, new HashSet<string> {asset},
        new HashSet<string> {pack}, new JArray(), (_,_)=>{});
    if (!Detect().Any(x=>(string)x["source"]=="Props.cok" && (int)x["count"]==1 && !(bool)x["containsSelection"]) ||
        Detect().Any(x=>(string)x["source"]==Path.GetFileName(target)))
        throw new Exception("Missing supplier or matched append target.");
    var originalBytes = File.ReadAllBytes(supplier);
    var replacement = File.ReadAllBytes(staged);
    var stopped = new PackageOperation();
    stopped.Stop();
    try { PackageUpdate.ReplaceVerified(supplier,staged,expected,stopped); throw new Exception("Stopped overwrite applied."); }
    catch(OperationCanceledException) { }
    if (!File.Exists(staged) || PackageUpdate.Fingerprint(supplier)!=expected) throw new Exception("Cancelled overwrite modified package.");
    var saved = PackageUpdate.ReplaceVerified(supplier,staged,expected);
    if (Detect().Any(x=>(string)x["source"]=="Props.cok")) throw new Exception("Stale catalog after replacement.");
    using (var zip = ZipFile.OpenRead(saved))
    using (var input = zip.GetEntry("Props.cok").Open())
    using (var id = new StreamReader(zip.GetEntry("Props.cok.cid").Open()))
    using (var bytes = new MemoryStream())
    {
        input.CopyTo(bytes);
        if (!bytes.ToArray().AsSpan().SequenceEqual(originalBytes) || id.ReadToEnd()!=asset ||
            File.ReadAllText(supplier+".cid")!=asset || !File.ReadAllBytes(supplier).AsSpan().SequenceEqual(replacement))
            throw new Exception("Replacement or backup mismatch.");
    }
    Console.WriteLine("Dependency modes, stale confirmation, overwrite and backup passed.");
    if (args.Length == 2 && File.Exists(args[1]))
    {
        var live = new PackageRules(new[] {new PackageRules.Rule {source=args[1],mode="optional"}}, name=>name,args[0]);
        using var houses = ZipFile.OpenRead(args[0]);
        var ids = PackageValidation.Index(houses);
        foreach (var item in ids) live.Exclude(item.Key,item.Value.FullName,false);
        Console.WriteLine($"Read-only match: {live.External.Count} of {ids.Count} CIDs.");
        var warnings = new JArray();
        var found = catalog.Find(Path.GetDirectoryName(args[0]),args[0],new HashSet<string>(),
            new HashSet<string>(ids.Keys,StringComparer.OrdinalIgnoreCase),warnings,(_,_)=>{});
        var match=found.Single(x=>(string)x["source"]==Path.GetFileName(args[1]));
        Console.WriteLine($"Detected {match} with {warnings.Count} scan warnings.");
        if ((int)match["count"]!=live.External.Count) throw new Exception("Catalog count mismatch.");
        if (live.External.Count == 0) throw new Exception("No overlap.");
    }
    using var updated = ZipFile.OpenRead(target);
    var index = PackageValidation.Index(updated);
    if (!index.ContainsKey(asset) || !index.ContainsKey(pack))
        throw new Exception("Updated package should contain both assets.");
    using var manifest = new StreamReader(updated.GetEntry("package.deps").Open());
    if (!manifest.ReadToEnd().Contains("159207")) throw new Exception("Dependency was not merged.");
    Console.WriteLine("Package update and byte-identical backup passed.");
}
finally { folder.Delete(true); }


// Optional integration check against read-only installed archives.
if (args.Length == 2 && Directory.Exists(args[1]))
{
    var published = PublishedPackage.Discover(args[1], Console.WriteLine);
    var prop = published.Single(p => p.Id == "159207");
    if (prop.Name != "Spanish Revival Prop Pack") throw new Exception("Missing published name: " + prop.Name);
    using var houses = ZipFile.OpenRead(args[0]);
    var contents = PackageValidation.Index(houses);
    var selected = contents.Where(i => i.Value.Name.StartsWith("SR Residential") && i.Value.Name.EndsWith(".Prefab.cid"))
        .Select(i => i.Key).ToHashSet();
    if (selected.Count == 0) throw new Exception("No houses in fixture.");
    foreach (var mode in new[] { "automatic", "optional", "embedded", "required" })
    {
        var input = mode == "automatic" ? null : new[]{new PackageRules.Rule{source=prop.Key,mode=mode,mod="123"}};
        var resolved = PackageRules.Resolve(input, n => n, published, selected, args[0]);
        foreach (var pair in contents) resolved.Exclude(pair.Key, pair.Value.Name, selected.Contains(pair.Key));
        if (mode == "required" || mode == "optional")
        {
            var temp = Directory.CreateTempSubdirectory();
            try
            {
                var staged = Path.Combine(temp.FullName, "staged.cok");
                File.Copy(args[0], staged);
                PackageUpdate.StripExternal(staged, resolved);
                using var filtered = ZipFile.OpenRead(staged);
                var kept = PackageValidation.Index(filtered);
                var maps = contents.Where(i => i.Value.Name.StartsWith("SR House Pack Props_") &&
                    i.Value.Name.EndsWith(".VTTexture.cid")).ToArray();
                if (maps.Length != 5 || maps.Any(i => kept.ContainsKey(i.Key) ||
                    filtered.GetEntry(i.Value.FullName[..^4]) != null)) throw new Exception("Prop textures remain.");
                var usage = new TextureUsage(TextureUsage.TextureIds(contents));
                usage.ReadArchive(houses, contents, resolved.External, null);
                if (TextureUsage.TextureIds(contents).Any(id => usage.SharedOrLocal(id) && !kept.ContainsKey(id)))
                    throw new Exception("Lost a house texture.");
                Console.WriteLine($"{mode}: five converted prop maps removed, {TextureUsage.TextureIds(kept).Count()} textures retained.");
            }
            finally { temp.Delete(true); }
        }
        Console.WriteLine($"{mode}: {resolved.External.Count} external, required {string.Join(",",resolved.Required)}, optional {string.Join(",",resolved.OptionalPackages)}");
        if (resolved.Required.Contains(prop.Id) != (mode == "automatic" || mode == "required") ||
            resolved.Optional.Contains(prop.Id) != (mode == "optional") ||
            resolved.External.Overlaps(prop.Assets) != (mode != "embedded") ||
            resolved.External.Contains("3c2273bfb8c2cba5b0620c668ca1dec5")) throw new Exception("Incorrect published rule.");
    }
    var imported = Path.Combine(Path.GetDirectoryName(args[1]), "..", "ImportedData");
    var sourceMaps = Directory.GetFiles(imported, "SR House Pack Props_*.Texture.cid", SearchOption.AllDirectories)
        .Select(f => File.ReadAllText(f)).ToArray();
    if (sourceMaps.Length > 0)
    {
        var usage = new TextureUsage(sourceMaps);
        foreach (var path in Directory.EnumerateFiles(imported, "*.Surface", SearchOption.AllDirectories))
        {
            if (!File.Exists(path + ".cid")) continue;
            var id = File.ReadAllText(path + ".cid");
            if (!contents.ContainsKey(id)) continue;
            using var stream = File.OpenRead(path);
            usage.Material(stream, prop.Assets.Contains(id));
        }
        if (sourceMaps.Count(usage.ExternalOnly) != 5) throw new Exception("Wrong source texture classification.");
        Console.WriteLine("Five source maps used only by external materials.");
    }
    var self = PackageRules.Resolve(null, n => n, published, new HashSet<string>{prop.Assets.First()}, "Renamed.cok");
    if (prop.Assets.Any(self.Contains)) throw new Exception("Selected package matched itself.");
}
