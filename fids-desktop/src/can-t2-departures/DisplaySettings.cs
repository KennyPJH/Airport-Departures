using System;

namespace PkxDepartures
{
    internal enum DisplayStyle { Xiamen, Guangzhou, Frankfurt, Itami, Haneda }
    internal enum DisplayLayout { Automatic, Single, Across, Stacked, Portrait, ThreeAcross, FourAcross }

    internal sealed class DisplaySettings
    {
        internal static readonly string[] StyleLabels = { "厦门样式", "广州 T2 样式", "法兰克福·FRA T1", "伊丹机械翻页", "东京羽田" };
        internal static readonly string[] LayoutLabels = { "自动", "单屏横向", "双屏并排", "双屏叠放", "单屏竖向", "三屏并排", "四屏并排" };
        internal static readonly int[] HourOptions = { 1, 2, 3, 4, 6, 8, 24 };

        internal DisplayStyle Style;
        internal FlapSource Source;
        internal int Hours;
        internal DisplayLayout Layout;

        internal DisplaySettings(DisplayStyle style, FlapSource source, int hours, DisplayLayout layout = DisplayLayout.Automatic)
        {
            Style = style;
            Source = source;
            Hours = hours;
            Layout = layout;
        }

        internal static string DefaultSourceId(DisplayStyle style)
        {
            switch (style)
            {
                case DisplayStyle.Xiamen: return "XMN";
                case DisplayStyle.Guangzhou: return "CAN";
                case DisplayStyle.Frankfurt: return "FRA T1";
                case DisplayStyle.Haneda: return "HND-international";
                case DisplayStyle.Itami: return "ITM";
                default: throw new ArgumentOutOfRangeException("style");
            }
        }

        internal static bool Supports(DisplayStyle style, DisplayLayout layout)
        {
            if (layout == DisplayLayout.Portrait) return style == DisplayStyle.Xiamen;
            if (layout == DisplayLayout.ThreeAcross || layout == DisplayLayout.FourAcross)
                return style == DisplayStyle.Frankfurt || style == DisplayStyle.Guangzhou;
            return true;
        }

        internal DisplayLayout EffectiveLayout { get { return Supports(Style, Layout) ? Layout : DisplayLayout.Automatic; } }

        internal int HorizontalPanels(int automatic)
        {
            switch (EffectiveLayout)
            {
                case DisplayLayout.Across:
                case DisplayLayout.Stacked: return 2;
                case DisplayLayout.ThreeAcross: return 3;
                case DisplayLayout.FourAcross: return 4;
                case DisplayLayout.Automatic: return automatic;
                default: return 1;
            }
        }
    }
}
