using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using ChnDepartures;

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
            foreach (var view in new Control[] { board, fra, xmn, itamiBoard, haneda })
                view.ContextMenuStrip = parentMenu;
            if (saverMode)
                SizeChanged += (sender, args) =>
                {
                    if (showXmn && settings.EffectiveLayout == DisplayLayout.Automatic && xmn.Portrait != (ClientSize.Width < ClientSize.Height))
                        ApplyLayout();
                };
        }

        internal async Task ConfigureIntegrated(DisplayStyle style, FlapSource source, int hours)
        {
            fra.Activate(false);
            itamiBoard.Activate(false);
            haneda.Activate(false);
            xmn.Activate(false);
            settings.Style = style;
            settings.Source = source;
            settings.Hours = hours;
            settings.Layout = DisplayLayout.Automatic;
            ApplySource();
            await ConfigureWindowAsync();
            SelectStyle();
            footer.Hide();
        }

        internal void ConfigureIntegratedPlayback(int pageSeconds, int languageSeconds)
        {
            if (showXmn) xmn.ConfigurePlayback(pageSeconds, languageSeconds);
            else if (showFra) fra.ConfigurePlayback(pageSeconds);
            else if (ShowHaneda) haneda.ConfigurePlayback(pageSeconds, languageSeconds);
            else if (showItami) itamiBoard.ConfigurePlayback(pageSeconds, languageSeconds);
        }

        internal void ChangeIntegratedLayout(DisplayLayout layout, int portraitPanels)
        {
            SelectLayout(layout);
            if (showXmn && portraitPanels > 1)
                xmn.ConfigureLayout(layout, true, portraitPanels);
        }
        internal Control IntegratedBoard { get { return showXmn ? (Control)xmn : showFra ? (Control)fra : showItami ? (Control)itami : board; } }
        internal ModuleStatus ReadIntegratedStatus()
        {
            if (showXmn)
                return new ModuleStatus { Updating = xmn.Updating, Failed = xmn.Failed, Updated = xmn.Updated, Demo = IntegratedDemo };

            var updated = showFra ? fra.Updated : itami.Updated;
            return new ModuleStatus
            {
                Updating = showFra ? fra.Updating : !itami.CanRefresh,
                Failed = showFra ? fra.Failed : itami.Error.Length > 0,
                Updated = updated.HasValue ? settings.Source.LocalTime(updated.Value).DateTime : (DateTime?)null,
                Demo = IntegratedDemo
            };
        }
        internal bool IntegratedDemo { get { return !settings.Source.Live; } }

        internal void MoveIntegratedMenuCommands(ContextMenuStrip target)
        {
            target = target ?? menu;
            foreach (var item in new[] { refreshItem, previousItem, nextItem, pauseItem, languageItem })
            {
                if (item.Owner == target) continue;
                item.Owner.Items.Remove(item);
                target.Items.Add(item);
            }
        }

        internal void RefreshIntegratedMenuCommands()
        {
            UpdateFooter();
        }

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
