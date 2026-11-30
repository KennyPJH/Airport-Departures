using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PkxDepartures
{
    internal partial class DepartureWindow
    {
        internal void MountIntegrated(ContextMenuStrip parentMenu, bool saverMode)
        {
            TopLevel = false;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            MinimumSize = System.Drawing.Size.Empty;
            Dock = DockStyle.Fill;
            fullScreen = true;
            screenSaver = saverMode;
            footer.Hide();
            foreach (var view in new Control[] { board, fra, xmn, itami })
                view.ContextMenuStrip = parentMenu;
            if (saverMode)
                SizeChanged += (sender, args) =>
                {
                    if (showXmn && settings.EffectiveLayout == DisplayLayout.Automatic && xmn.Portrait != (ClientSize.Width < ClientSize.Height))
                        ApplyLayout();
                };
        }

        internal async Task ConfigureIntegrated(DisplayStyle style, FlapSource source, int hours, DisplayLayout layout)
        {
            fra.Activate(false);
            itami.Activate(false);
            xmn.Activate(false);
            settings.Style = style;
            settings.Source = source;
            settings.Hours = hours;
            settings.Layout = layout <= DisplayLayout.FourAcross ? layout : DisplayLayout.Automatic;
            ApplySource();
            await ConfigureWindowAsync();
            SelectStyle();
            footer.Hide();
        }

        internal void ChangeIntegratedLayout(DisplayLayout layout) { SelectLayout(layout); }
        internal Control IntegratedBoard { get { return showXmn ? (Control)xmn : showFra ? (Control)fra : showItami ? (Control)itami : board; } }
        internal string IntegratedStatus { get { return connection.Text; } }
        internal bool IntegratedDemo { get { return !settings.Source.Live; } }

        internal void IntegratedKey(Keys key)
        {
            switch (key)
            {
                case Keys.F5: RefreshItemFromKeyboard(true); break;
                case Keys.E: ChangeVisibleLanguage(); break;
                case Keys.Space: PauseVisible(); break;
                case Keys.Left: case Keys.PageUp: TurnVisible(-1); break;
                case Keys.Right: case Keys.PageDown: TurnVisible(1); break;
            }
        }
    }
}
