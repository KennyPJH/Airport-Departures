using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace PekT2Departures
{
    internal sealed partial class BoardView
    {
        private sealed class MemoryFont
        {
            internal PrivateFontCollection Collection;
            internal IntPtr Memory;
            internal IntPtr GdiHandle;
        }
        private static readonly Dictionary<string, MemoryFont> BundledFonts = new Dictionary<string, MemoryFont>();
        private static readonly object FontLock = new object();

        [DllImport("gdi32.dll")]
        private static extern IntPtr AddFontMemResourceEx(IntPtr data, uint length, IntPtr reserved, ref uint count);

        private static Font EmbeddedFont(string family, float size, GraphicsUnit unit = GraphicsUnit.Pixel, FontStyle style = FontStyle.Bold)
        {
            lock (FontLock)
            {
                MemoryFont loaded;
                if (!BundledFonts.TryGetValue(family, out loaded))
                {
                    using (var resource = AirportBoards.RuntimeAssets.Open(typeof(BoardView).Assembly, "Pek.Font." + family + ".gz"))
                    {
                        if (resource == null) throw new InvalidDataException("Missing embedded font: " + family);
                        using (var gzip = new GZipStream(resource, CompressionMode.Decompress))
                        using (var output = new MemoryStream())
                        {
                            gzip.CopyTo(output);
                            byte[] bytes = output.ToArray();
                            IntPtr memory = Marshal.AllocCoTaskMem(bytes.Length);
                            Marshal.Copy(bytes, 0, memory, bytes.Length);
                            var collection = new PrivateFontCollection();
                            uint count = 0;
                            IntPtr handle = AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, ref count);
                            if (handle == IntPtr.Zero || count == 0)
                            {
                                collection.Dispose();
                                Marshal.FreeCoTaskMem(memory);
                                throw new InvalidDataException("Cannot register embedded font: " + family);
                            }
                            collection.AddMemoryFont(memory, bytes.Length);
                            // Both GDI (menus) and GDI+ (board outlines) retain these resources for the process lifetime.
                            BundledFonts[family] = loaded = new MemoryFont {Collection = collection, Memory = memory, GdiHandle = handle};
                        }
                    }
                }
                FontFamily face = loaded.Collection.Families[0];
                foreach (var candidate in loaded.Collection.Families) if (candidate.Name == family) face = candidate;
                return new Font(face, size, style, unit);
            }
        }

        internal static Font DisplayFont(float size, GraphicsUnit unit = GraphicsUnit.Pixel)
        {
            return EmbeddedFont("Microsoft YaHei", size, unit, FontStyle.Regular);
        }
    }
}

