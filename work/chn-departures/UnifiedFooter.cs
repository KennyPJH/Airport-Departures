using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ChnDepartures
{
    internal sealed class UnifiedFooter : StatusStrip
    {
        internal readonly ToolStripStatusLabel Identity = new ToolStripStatusLabel { AutoSize = false, Anchor = AnchorStyles.Top | AnchorStyles.Left, TextAlign = ContentAlignment.MiddleLeft };
        internal readonly ToolStripStatusLabel UpdateStatus = new ToolStripStatusLabel { Anchor = AnchorStyles.Top | AnchorStyles.Left };
        internal readonly ToolStripDropDownButton Styles = new ToolStripDropDownButton("UI 版式");
        internal readonly ToolStripDropDownButton Airports = new ToolStripDropDownButton("选择机场");
        internal readonly ToolStripDropDownButton Flights = new ToolStripDropDownButton("选择航站楼/航班");
        internal readonly ToolStripDropDownButton Categories = new ToolStripDropDownButton("航班类别");
        internal readonly ToolStripDropDownButton TimeWindow = new ToolStripDropDownButton("时间窗");
        internal readonly ToolStripDropDownButton Layouts = new ToolStripDropDownButton("屏幕布局");
        internal readonly ToolStripStatusLabel Clock = new ToolStripStatusLabel();
        internal readonly ToolStripDropDownButton Options = new ToolStripDropDownButton("选项");
        private readonly ToolStripStatusLabel spacer = new ToolStripStatusLabel { AutoSize = false, Margin = Padding.Empty, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        private bool arranging, stacked;
        private string marginKey;

        internal UnifiedFooter()
        {
            Dock = DockStyle.Bottom;
            BackColor = Color.FromArgb(22, 26, 45);
            ForeColor = Color.FromArgb(211, 221, 241);
            Font = DisplayFonts.Footer();
            Padding = new Padding(10, 4, 10, 4);
            LayoutStyle = ToolStripLayoutStyle.Flow;
            AutoSize = true; SizingGrip = false;
            Options.ShowDropDownArrow = false;
            Options.Margin = new Padding(0, 1, 0, 1);
            Items.AddRange(new ToolStripItem[] { Identity, UpdateStatus, spacer, Airports, Flights, Clock, Options });
            foreach (var button in new[] { Airports, Flights, Options })
            {
                button.DropDownDirection = ToolStripDropDownDirection.AboveLeft;
            }
            Layout += (sender, args) => ArrangeItems();
            SizeChanged += (sender, args) => ArrangeItems();
            foreach (ToolStripItem item in Items) item.TextChanged += (sender, args) => ArrangeItems();
        }

        internal void AddIntegratedSelectors(Font menuFont)
        {
            Items.Insert(Items.IndexOf(Airports), Styles);
            int next = Items.IndexOf(Flights) + 1;
            Items.Insert(next, Categories);
            Items.Insert(next + 1, TimeWindow);
            Items.Insert(next + 2, Layouts);
            foreach (var selector in new[] { Styles, Airports, Flights, Categories, TimeWindow, Layouts })
            {
                selector.DropDownDirection = ToolStripDropDownDirection.AboveLeft;
                selector.DropDown.Font = menuFont;
            }
            ArrangeItems();
        }

        internal static void ApplyMenuFont(ToolStripItemCollection items, Font font)
        {
            foreach (ToolStripItem item in items)
            {
                item.Font = font;
                var submenu = item as ToolStripMenuItem;
                if (submenu == null || !submenu.HasDropDownItems) continue;
                submenu.DropDown.Font = font;
                ApplyMenuFont(submenu.DropDownItems, font);
            }
        }

        internal void ArrangeItems()
        {
            if (arranging || IsDisposed || Identity == null) return;
            arranging = true;
            SuspendLayout();
            try
            {
                int available = Math.Max(1, ClientSize.Width - Padding.Horizontal);
                int rightWidth = Items.Cast<ToolStripItem>().Skip(Items.IndexOf(spacer) + 1)
                    .Sum(item => item.GetPreferredSize(Size.Empty).Width + item.Margin.Horizontal);
                int titleWidth = TextRenderer.MeasureText(Identity.Text, Font).Width + 8;
                int updateWidth = UpdateStatus.GetPreferredSize(Size.Empty).Width + UpdateStatus.Margin.Horizontal;
                stacked = titleWidth + updateWidth + rightWidth + 12 > available;
                int height = Options.GetPreferredSize(Size.Empty).Height;
                Identity.Width = stacked ? Math.Max(100, Math.Min(titleWidth, available - updateWidth - 6)) : titleWidth;
                Identity.Height = height;
                Identity.ToolTipText = Identity.Text;
                spacer.Size = new Size(Math.Max(1, available - rightWidth - (stacked ? 0 : titleWidth + updateWidth + Identity.Margin.Horizontal)), height);
                var flow = (FlowLayoutSettings)LayoutSettings;
                flow.WrapContents = true;
                flow.SetFlowBreak(UpdateStatus, stacked);
            }
            finally { ResumeLayout(true); arranging = false; }
        }

        internal void AlignTextMargins()
        {
            string key = Identity.Text.Split('·')[0] + "|" + Font.Name + "|" + Font.Height;
            if (marginKey == key || !Visible || Width < 1 || Height < 1 || !Options.Visible) return;
            // Status labels and drop-down buttons use slightly different native glyph
            // padding. Calibrate once per city/font, so the visible words share equal edges.
            for (int pass = 0; pass < 2; pass++)
            {
                using (var image = new Bitmap(Width, Height))
                {
                    DrawToBitmap(image, ClientRectangle);
                    int left = TextEdge(image, Identity.Bounds, true);
                    int last = TextEdge(image, Options.Bounds, false);
                    if (left == int.MaxValue || last < 0) return;
                    int right = Width - 1 - last;
                    if (Math.Abs(left - right) <= 1) break;
                    Padding = new Padding(Padding.Left, Padding.Top, Math.Max(0, Padding.Right - (right - left)), Padding.Bottom);
                    ArrangeItems();
                }
            }
            marginKey = key;
        }

        private int TextEdge(Bitmap image, Rectangle bounds, bool first)
        {
            int result = first ? int.MaxValue : -1;
            for (int y = bounds.Top; y < Math.Min(image.Height, bounds.Bottom); y++)
                for (int x = bounds.Left; x < Math.Min(image.Width, bounds.Right); x++)
                {
                    Color pixel = image.GetPixel(x, y);
                    if (Math.Abs(pixel.R - ForeColor.R) < 20 && Math.Abs(pixel.G - ForeColor.G) < 20 && Math.Abs(pixel.B - ForeColor.B) < 20)
                        result = first ? Math.Min(result, x) : Math.Max(result, x);
                }
            return result;
        }
    }
}
