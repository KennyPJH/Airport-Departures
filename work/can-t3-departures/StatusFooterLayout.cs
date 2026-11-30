using System;
using System.Drawing;
using System.Windows.Forms;

namespace AirportBoards
{
    // Reserve the clock and options before allocating remaining space to status text.
    internal sealed class StatusFooterLayout
    {
        private readonly StatusStrip strip;
        private readonly ToolStripStatusLabel status, clock, spacer;
        private readonly ToolStripDropDownButton options;
        private bool arranging, stacked;
        private string fullClock;

        internal static void Attach(StatusStrip strip, ToolStripStatusLabel status,
            ToolStripStatusLabel clock, ToolStripDropDownButton options)
        {
            new StatusFooterLayout(strip, status, clock, options).Arrange();
        }

        private StatusFooterLayout(StatusStrip strip, ToolStripStatusLabel status,
            ToolStripStatusLabel clock, ToolStripDropDownButton options)
        {
            this.strip = strip; this.status = status; this.clock = clock; this.options = options;
            fullClock = clock.Text;
            spacer = new ToolStripStatusLabel { AutoSize = false, Text = "", Margin = Padding.Empty, Anchor = AnchorStyles.Top | AnchorStyles.Left };
            status.Spring = false;
            status.AutoSize = false;
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            status.AutoToolTip = true;
            strip.AutoSize = false;
            strip.SizeChanged += (sender, args) => Arrange();
            strip.FontChanged += (sender, args) => Arrange();
            strip.Layout += (sender, args) => Arrange();
            status.TextChanged += (sender, args) => { status.ToolTipText = status.Text; Arrange(); };
            options.TextChanged += (sender, args) => Arrange();
            clock.TextChanged += (sender, args) =>
            {
                if (!arranging) fullClock = clock.Text;
                Arrange();
            };
        }

        private void Arrange()
        {
            if (arranging || strip.IsDisposed || strip.Items.Count == 0) return;
            arranging = true;
            strip.SuspendLayout();
            try
            {
                // The source caption survives nested layout events and temporary compact labels.
                if (clock.Tag is string) fullClock = (string)clock.Tag;
                int grip = strip.SizingGrip ? Math.Max(16, strip.Font.Height * 2 / 3) : 0;
                int available = Math.Max(1, strip.ClientSize.Width - strip.Padding.Horizontal - grip - 4);
                options.AutoSize = true;
                clock.AutoSize = true;
                clock.Text = fullClock;
                clock.ToolTipText = fullClock;
                int optionWidth = options.GetPreferredSize(Size.Empty).Width + options.Margin.Horizontal;
                int clockWidth = clock.GetPreferredSize(Size.Empty).Width + clock.Margin.Horizontal;
                int minimumStatus = strip.Font.Height * 6;
                bool nextStacked = available < optionWidth + clockWidth + minimumStatus + status.Margin.Horizontal;
                if (optionWidth + clockWidth + 4 > available)
                {
                    // Preserve the time on very narrow/high-DPI windows; the tooltip retains its zone.
                    int separator = fullClock.IndexOf(' ');
                    if (separator > 0) clock.Text = fullClock.Substring(0, separator);
                    clockWidth = clock.GetPreferredSize(Size.Empty).Width + clock.Margin.Horizontal;
                }
                if (strip.LayoutStyle != ToolStripLayoutStyle.Flow || nextStacked != stacked)
                {
                    stacked = nextStacked;
                    strip.Items.Clear();
                    strip.LayoutStyle = ToolStripLayoutStyle.Flow;
                    strip.Items.AddRange(stacked ? new ToolStripItem[] { status, spacer, clock, options } :
                        new ToolStripItem[] { status, clock, options });
                    var flow = (FlowLayoutSettings)strip.LayoutSettings;
                    flow.WrapContents = true;
                    flow.SetFlowBreak(status, stacked);
                }
                int itemHeight = options.GetPreferredSize(Size.Empty).Height;
                int rowHeight = Math.Max(itemHeight + status.Margin.Vertical, Math.Max(itemHeight + options.Margin.Vertical, clock.GetPreferredSize(Size.Empty).Height + clock.Margin.Vertical));
                strip.Height = strip.Padding.Vertical + rowHeight * (stacked ? 2 : 1);
                int otherWidth = optionWidth + clockWidth;
                status.Width = Math.Max(1, available - status.Margin.Horizontal - (stacked ? 0 : otherWidth));
                status.Height = options.GetPreferredSize(Size.Empty).Height;
                spacer.Size = new Size(Math.Max(1, available - otherWidth), status.Height);
            }
            finally
            {
                strip.ResumeLayout(true);
                arranging = false;
            }
        }
    }
}
