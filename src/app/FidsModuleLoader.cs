using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace ChnDepartures
{
    internal static class FidsModuleLoader
    {
        private static readonly HashSet<string> Modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Fids.Core", "XMN", "FRA_T1", "ITM", "HND"
        };

        internal static void Register()
        {
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            return Modules.Contains(name) && File.Exists(AirportModule.PathFor(name))
                ? Assembly.LoadFrom(AirportModule.PathFor(name))
                : null;
        }

        internal static void RequireFiles()
        {
            foreach (string name in Modules)
            {
                if (!File.Exists(AirportModule.PathFor(name)))
                    throw new FileNotFoundException("找不到版式模块 " + name + ".dll。请解压完整的运行目录。");
                string index = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resources", name + ".tsv");
                if (!File.Exists(index))
                    throw new FileNotFoundException("找不到版式资源索引 " + name + ".tsv。请解压完整的运行目录。");
            }
        }
    }
}
