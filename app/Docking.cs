using System.Windows;
using Point = System.Windows.Point;

namespace CodexDragonPet;

public sealed class ExitTracker
{
    private bool seen;
    private long? missing;
    public bool ShouldClose(HostState state, bool enabled, long now)
    {
        if (state != HostState.Stopped)
        {
            if (state != HostState.Pending) seen = true;
            missing = null;
            return false;
        }
        if (!seen || !enabled) { missing = null; return false; }
        missing ??= now;
        return now - missing.Value >= 3000;
    }
}

public static class Docking
{
    public static double Limit(double value, double start, double end, double size) =>
        Math.Clamp(value, start, Math.Max(start, end - size));

    public static string Nearest(Rect area, double x, double y) =>
        (y < area.Top + area.Height / 2 ? "top-" : "bottom-") +
        (x < area.Left + area.Width / 2 ? "left" : "right");

    public static Point Position(Rect area, double width, double height, string corner) =>
        new(corner.EndsWith("left") ? area.Left : area.Right - width,
            corner.StartsWith("top") ? area.Top : area.Bottom - height);
}
