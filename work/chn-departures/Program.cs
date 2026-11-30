using System;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyTitle("Airport-Departures · 整合版")]
[assembly: System.Reflection.AssemblyDescription("Integrated airport departure displays for China")]
[assembly: System.Reflection.AssemblyVersion("1.2.0.0")]

namespace ChnDepartures
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainWindow(integrated: true, startHaneda: Array.Exists(args,
                arg => string.Equals(arg, "--haneda", StringComparison.OrdinalIgnoreCase))));
        }
    }
}
