using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CodexDragonPet;

public enum HostState { Stopped, Pending, Hidden, Minimized, Visible }
public sealed record CodexWindowInfo(IntPtr Handle, int ProcessId, NativeWin32.RECT Rect, HostState State);

public static class NativeWin32
{
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public static void HideFromAltTab(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            var exStyle = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(exStyle | WS_EX_TOOLWINDOW | 0x08000000L));
        }
        catch { }
    }

    public static bool TryGetVisibleBounds(IntPtr hwnd, out RECT rect)
    {
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>()) == 0
            && rect.Width > 100 && rect.Height > 100)
        {
            return true;
        }
        return GetWindowRect(hwnd, out rect) && rect.Width > 100 && rect.Height > 100;
    }

    private delegate bool EnumProc(IntPtr h, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);

    [DllImport("user32.dll")] public static extern bool ShowOwnedPopups(IntPtr owner, bool show);

    private static IntPtr _bound;
    private static int _pid;

    public static CodexWindowInfo FindCodexWindow()
    {
        var fg = GetForegroundWindow();
        CodexWindowInfo? active = null, previous = null, first = null;
        var name = new System.Text.StringBuilder(128);
        EnumWindows((h, _) =>
        {
            if (GetWindow(h, 4) != 0 || GetClassName(h, name, name.Capacity) == 0 ||
                name.ToString() != "Chrome_WidgetWin_1") return true;
            GetWindowThreadProcessId(h, out uint id);
            try
            {
                if (h != _bound || id != _pid)
                {
                using var process = Process.GetProcessById((int)id);
                if (process.ProcessName is not ("ChatGPT" or "Codex") ||
                    process.MainModule?.FileName.Contains(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) != true)
                    return true;
                }
            }
            catch (Exception) { return true; }
            bool valid = TryGetVisibleBounds(h, out var rect);
            var state = !IsWindowVisible(h) ? HostState.Hidden : IsIconic(h) ? HostState.Minimized :
                !valid ? HostState.Pending : HostState.Visible;
            if (state == HostState.Visible &&
                DwmGetWindowAttribute(h, 14, out var cloak, sizeof(int)) == 0 && cloak.Left != 0)
                state = HostState.Hidden;
            var candidate = new CodexWindowInfo(h, (int)id, rect, state);
            if (h == fg && state == HostState.Visible) active = candidate;
            if (h == _bound && id == _pid) previous = candidate;
            if (first == null || state > first.State) first = candidate;
            return active == null;
        }, 0);
        var match = active ?? (previous?.State == HostState.Visible ? previous : first ?? previous);
        if (match != null)
        {
            _bound = match.Handle;
            _pid = match.ProcessId;
            return match;
        }
        var state = HostState.Stopped;
        foreach (var p in Process.GetProcessesByName("ChatGPT"))
        {
            using (p)
            {
                try
                {
                    if (p.MainModule?.FileName.Contains(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) == true)
                        state = HostState.Pending;
                }
                catch (Exception) { state = HostState.Pending; }
            }
        }
        return new(0, 0, default, state);
    }

    public static void SyncLayer(IntPtr pet, IntPtr host, bool minimize)
    {
        if (minimize)
        {
            if (!IsIconic(pet)) ShowWindow(pet, 7); // SW_SHOWMINNOACTIVE
            return;
        }
        if (IsIconic(pet)) ShowWindow(pet, 4); // SW_SHOWNOACTIVATE
        var above = GetWindow(host, 3); // GW_HWNDPREV
        if (above == pet) return;
        if (above != 0 && (GetWindowLongPtr64(above, GWL_EXSTYLE).ToInt64() & 8) != 0) above = 0;
        SetWindowPos(pet, above, 0, 0, 0, 0, 0x0013 | 0x0200); // no move, resize, activation or owner reorder
    }
}
