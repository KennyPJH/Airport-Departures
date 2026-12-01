using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace AirportBoards
{
    internal static class RuntimeAssets
    {
        private static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
        private static readonly Dictionary<Assembly, Dictionary<string, string>> Catalogs =
            new Dictionary<Assembly, Dictionary<string, string>>();

        internal static Stream Open(Assembly owner, string name)
        {
            string path = FilePath(owner, name);
            return path == null ? owner.GetManifestResourceStream(name) : File.OpenRead(path);
        }

        internal static string FilePath(Assembly owner, string name)
        {
            string path;
            return Catalog(owner).TryGetValue(name, out path) ? path : null;
        }

        internal static string[] Names(Assembly owner)
        {
            return Catalog(owner).Keys.Concat(owner.GetManifestResourceNames()).Distinct(StringComparer.Ordinal).ToArray();
        }

        internal static void RequirePackage(Assembly owner)
        {
            if (Catalog(owner).Count == 0 || !Directory.Exists(Path.Combine(Root, "modules")))
                throw new FileNotFoundException("找不到运行资源。请将整个运行目录解压到同一位置，再启动程序。");
        }

        private static Dictionary<string, string> Catalog(Assembly owner)
        {
            lock (Catalogs)
            {
                Dictionary<string, string> result;
                if (Catalogs.TryGetValue(owner, out result)) return result;
                result = new Dictionary<string, string>(StringComparer.Ordinal);
                string index = Path.Combine(Root, "resources", owner.GetName().Name + ".tsv");
                if (File.Exists(index))
                {
                    string assetRoot = Path.Combine(Root, "assets") + Path.DirectorySeparatorChar;
                    foreach (string line in File.ReadLines(index))
                    {
                        string[] fields = line.Split('\t');
                        if (fields.Length != 2) throw new InvalidDataException("Invalid asset index: " + index);
                        string file = Path.GetFullPath(Path.Combine(Root, fields[1]));
                        if (!file.StartsWith(assetRoot, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Asset is outside the package: " + fields[1]);
                        result.Add(fields[0], file);
                    }
                }
                Catalogs.Add(owner, result);
                return result;
            }
        }
    }
}
