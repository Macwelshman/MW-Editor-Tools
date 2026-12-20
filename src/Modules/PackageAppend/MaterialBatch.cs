using System;
using System.Collections.Generic;
using System.IO;

namespace MW.EditorTools.Modules.PackageAppend
{
    // A single native build only. Never reuse results across builds or by name.
    internal sealed class MaterialBatch<T>
    {
        internal readonly List<T> Unique = new List<T>();
        internal readonly List<T> Retained = new List<T>();
        internal readonly Dictionary<T,List<T>> Copies = new Dictionary<T,List<T>>();
        private readonly Dictionary<string,T> originals = new Dictionary<string,T>(StringComparer.Ordinal);
        internal int Skipped { get; private set; }

        internal void Add(T item, bool external, Func<T,Stream> open)
        {
            if (external) { Skipped++; return; }
            Retained.Add(item);
            using (var stream = open(item))
            {
                // Only group small version-1 source materials without a VT header.
                // Already baked materials and unknown formats use the native path.
                if (stream.CanSeek && stream.Length >= 32 && stream.Length <= 65536)
                {
                    var bytes = Read(stream);
                    if (bytes[0] == 1 && bytes[1] == 0 && bytes[6] == 0)
                    {
                        var key = Convert.ToBase64String(bytes);
                        if (originals.TryGetValue(key, out var original))
                        {
                            if (!Copies.TryGetValue(original, out var aliases))
                                Copies.Add(original, aliases = new List<T>());
                            aliases.Add(item);
                            return;
                        }
                        originals.Add(key, item);
                    }
                }
            }
            Unique.Add(item);
        }

        internal static byte[] Read(Stream stream)
        {
            using (var data = new MemoryStream())
            {
                stream.CopyTo(data);
                return data.ToArray();
            }
        }
    }
}
