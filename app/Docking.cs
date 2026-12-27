using System.Windows;
using Point = System.Windows.Point;

namespace CodexDragonPet;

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
