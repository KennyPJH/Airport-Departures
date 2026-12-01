using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace ChnDepartures
{
    internal static class DisplayFonts
    {
        private static PrivateFontCollection fonts;
        private static IntPtr memory, gdi;
        [DllImport("gdi32.dll")]
        private static extern IntPtr AddFontMemResourceEx(IntPtr data, uint length, IntPtr reserved, ref uint count);
        internal static Font Footer()
        {
            if (fonts == null)
            {
                using (var stream = AirportBoards.RuntimeAssets.Open(typeof(DisplayFonts).Assembly, "Chn.Font.HarmonyOS.gz"))
                using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
                using (var bytes = new MemoryStream())
                {
                    gzip.CopyTo(bytes);
                    byte[] buffer = bytes.ToArray();
                    memory = Marshal.AllocCoTaskMem(buffer.Length);
                    Marshal.Copy(buffer, 0, memory, buffer.Length);
                    fonts = new PrivateFontCollection();
                    uint count = 0;
                    gdi = AddFontMemResourceEx(memory, (uint)buffer.Length, IntPtr.Zero, ref count);
                    if (gdi == IntPtr.Zero || count == 0) throw new InvalidDataException("Embedded footer font registration failed.");
                    fonts.AddMemoryFont(memory, buffer.Length);
                }
            }
            return new Font(fonts.Families[0], 12f, FontStyle.Bold, GraphicsUnit.Point);
        }
    }
}
