using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace MW.EditorTools.Modules.PackageAppend
{
    // The native builder assigns new IDs to VT textures. Read the references
    // in each pass independently, never infer ownership from filenames.
    internal sealed class TextureUsage
    {
        internal static bool IsTexture(string extension) =>
            string.Equals(extension, ".Texture", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".VTTexture", StringComparison.OrdinalIgnoreCase);

        internal static bool IsMaterial(string extension) =>
            string.Equals(extension, ".Surface", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".VTSurface", StringComparison.OrdinalIgnoreCase);

        private readonly Dictionary<uint,List<(string id, byte[] bytes)>> candidates =
            new Dictionary<uint,List<(string, byte[])>>();
        private readonly HashSet<string> removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> retained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal TextureUsage(IEnumerable<string> textures)
        {
            foreach (var id in textures.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                // Colossal Hash128 displays each byte low nibble first.
                var bytes = new byte[16];
                for (var n = 0; n < bytes.Length; n++)
                {
                    var value = Convert.ToByte(id.Substring(n * 2, 2), 16);
                    bytes[n] = (byte)((value >> 4) | ((value & 15) << 4));
                }
                var prefix = BitConverter.ToUInt32(bytes, 0);
                if (!candidates.TryGetValue(prefix, out var bucket))
                    candidates.Add(prefix, bucket = new List<(string, byte[])>());
                bucket.Add((id, bytes));
            }
        }

        internal void Material(Stream stream, bool external)
        {
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                var bytes = buffer.GetBuffer();
                for (int i = 0; i <= buffer.Length - 16; i++)
                {
                    if (!candidates.TryGetValue(BitConverter.ToUInt32(bytes, i), out var bucket)) continue;
                    foreach (var candidate in bucket)
                    {
                        int n = 4;
                        while (n < 16 && bytes[i+n] == candidate.bytes[n]) n++;
                        if (n == 16) (external ? removed : retained).Add(candidate.id);
                    }
                }
            }
        }

        internal void Keep(IEnumerable<string> references) => retained.UnionWith(references);
        internal bool SharedOrLocal(string id) => retained.Contains(id);
        internal bool ExternalOnly(string id) => removed.Contains(id) && !retained.Contains(id);

        internal void ReadArchive(ZipArchive zip, Dictionary<string,ZipArchiveEntry> index,
            HashSet<string> external, PackageOperation operation)
        {
            // A retained mesh may point directly at a supplier's material.
            // Resolve prefab references first so archive order cannot affect ownership.
            var materials = new List<(string id, string path)>();
            foreach (var entry in index)
            {
                operation?.Check();
                var path = entry.Value.FullName;
                path = path.Substring(0, path.Length - 4);
                var extension = Path.GetExtension(path);
                var excluded = external.Contains(entry.Key);
                if (IsMaterial(extension))
                    materials.Add((entry.Key, path));
                else if (!excluded && extension.Equals(".Prefab", StringComparison.OrdinalIgnoreCase))
                {
                    using (var reader = new StreamReader(zip.GetEntry(path).Open()))
                        Keep(PackageValidation.References(reader.ReadToEnd()));
                }
            }
            foreach (var item in materials)
            {
                operation?.Check();
                using (var stream = zip.GetEntry(item.path).Open())
                    Material(stream, external.Contains(item.id) && !retained.Contains(item.id));
            }
        }

        internal static IEnumerable<string> TextureIds(Dictionary<string,ZipArchiveEntry> index) =>
            index.Where(pair => IsTexture(Path.GetExtension(Path.GetFileNameWithoutExtension(pair.Value.Name))))
                .Select(pair => pair.Key);
    }
}
