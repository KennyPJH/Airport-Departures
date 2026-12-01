using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PekT2Departures
{
    internal sealed partial class BoardView
    {
        private sealed class TextRun
        {
            public string Text;
            public Font Font;
            public bool RightToLeft;
            public float X, Width;
            public RectangleF Ink;
            public GraphicsPath Outline;
        }

        private sealed class TextLayout
        {
            public TextRun[] Runs;
            public float Width;
            public RectangleF Ink;
        }

        private readonly Dictionary<Tuple<string, Font>, TextLayout> textLayouts = new Dictionary<Tuple<string, Font>, TextLayout>();
        private readonly Dictionary<Tuple<string, float>, Font> fallbackFonts = new Dictionary<Tuple<string, float>, Font>();

        // All script fonts are loaded from executable resources.
        private static string ScriptFont(string value)
        {
            foreach (char c in value)
            {
                if (c >= '\u0600' && c <= '\u08ff') return "Tahoma";
                if (c >= '\u0900' && c <= '\u0dff') return "Nirmala UI";
                if ((c >= '\u0e00' && c <= '\u0e7f') || (c >= '\u1780' && c <= '\u17ff')) return "Leelawadee UI";
                if (c >= '\u10a0' && c <= '\u10ff') return "Segoe UI";
                if (c >= '\u1200' && c <= '\u137f') return "Ebrima";
                if ((c >= '\uac00' && c <= '\ud7af') || (c >= '\u1100' && c <= '\u11ff')) return "Malgun Gothic";
            }
            foreach (char c in value) if (c >= '\u2e80') return "Microsoft YaHei";
            return "Arial";
        }

        private StringFormat RunFormat(bool rtl)
        {
            var aligned = (StringFormat)format.Clone();
            aligned.LineAlignment = StringAlignment.Near;
            if (rtl) aligned.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            return aligned;
        }

        private TextLayout GetTextLayout(Graphics g, string value, Font font)
        {
            var key = Tuple.Create(value, font);
            TextLayout layout;
            if (textLayouts.TryGetValue(key, out layout)) return layout;
            var runs = new List<TextRun>();
            float offset = 0;
            RectangleF ink = RectangleF.Empty;
            var segments = value.Split(new[]{" / "}, StringSplitOptions.None);
            for (int i = 0; i < segments.Length * 2 - 1; i++)
            {
                string text = i % 2 == 0 ? segments[i / 2] : " / ";
                if (text.Length == 0) continue;
                string family = ScriptFont(text);
                Font selected = font;
                if (family != null)
                {
                    var fontKey = Tuple.Create(family, font.Size);
                    if (!fallbackFonts.TryGetValue(fontKey, out selected))
                        fallbackFonts[fontKey] = selected = EmbeddedFont(family, font.Size, GraphicsUnit.Pixel, family == "Arial" || family == "Microsoft YaHei" ? FontStyle.Regular : FontStyle.Bold);
                }
                bool rtl = family == "Tahoma";
                using (var aligned = RunFormat(rtl))
                using (var path = new GraphicsPath())
                {
                    float width = g.MeasureString(text, selected, int.MaxValue, aligned).Width;
                    path.AddString(text, selected.FontFamily, (int)selected.Style, selected.Size, PointF.Empty, aligned);
                    RectangleF bounds = path.GetBounds();
                    var translated = bounds;
                    translated.Offset(offset + (rtl ? width : 0), 0);
                    ink = runs.Count == 0 ? translated : RectangleF.Union(ink, translated);
                    runs.Add(new TextRun {Text = text, Font = selected, RightToLeft = rtl, X = offset, Width = width, Ink = bounds, Outline = (GraphicsPath)path.Clone()});
                    offset += width;
                }
            }
            return textLayouts[key] = new TextLayout {Runs = runs.ToArray(), Width = offset, Ink = ink};
        }

        private void ClearTextLayouts()
        {
            foreach (var layout in textLayouts.Values)
                foreach (var run in layout.Runs)
                    run.Outline.Dispose();
            textLayouts.Clear();
        }
    }
}
