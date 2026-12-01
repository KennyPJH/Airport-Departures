using System;
using System.Windows.Forms;
using System.Runtime.CompilerServices;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyTitle("Airport-Departures · 整合版")]
[assembly: System.Reflection.AssemblyDescription("Integrated airport departure displays for China")]
[assembly: System.Reflection.AssemblyVersion("1.2.1.0")]

namespace ChnDepartures
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            FidsModuleLoader.Register();
            Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (!CheckRuntime(true)) return;
            Application.Run(new MainWindow(integrated: true, startHaneda: Array.Exists(args,
                arg => string.Equals(arg, "--haneda", StringComparison.OrdinalIgnoreCase))));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RequireHostResources()
        {
            AirportBoards.RuntimeAssets.RequirePackage(typeof(Program).Assembly);
        }

        internal static bool CheckRuntime(bool showError)
        {
            try
            {
                FidsModuleLoader.RequireFiles();
                RequireHostResources();
                return true;
            }
            catch (System.IO.IOException error)
            {
                if (showError)
                    MessageBox.Show(error.Message, "Airport-Departures", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }
}
