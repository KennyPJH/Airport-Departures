using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PkxDepartures
{
    // Shared drawing primitives only; this executable contains no other airport modes.
    internal sealed partial class BoardView
    {
        internal static GraphicsPath Rounded(RectangleF cell, float diameter)
        {
            var path = new GraphicsPath();
            path.AddArc(cell.X, cell.Y, diameter, diameter, 180, 90);
            path.AddArc(cell.Right - diameter, cell.Y, diameter, diameter, 270, 90);
            path.AddArc(cell.Right - diameter, cell.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(cell.X, cell.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal static class AirportFeed
    {
        internal static DateTime BeijingTime() { return DateTime.UtcNow.AddHours(8); }
    }
}
