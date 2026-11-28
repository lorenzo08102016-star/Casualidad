using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Casualidad;

public sealed class WindowCandidate
{
    public IntPtr Handle { get; init; }
    public int ProcessId { get; init; }
    public string ProcessName { get; init; } = "";
    public string Title { get; init; } = "";
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public long ProcessStartTimeUtcTicks { get; init; }

    public string DisplayLabel =>
        $"{Title} | {ProcessName} (PID {ProcessId}) | {Width}×{Height} | X:{X} Y:{Y}";

    public override string ToString() => DisplayLabel;
}

public static class WindowScanner
{
    private const uint WM_CLOSE = 0x0010;
    private const int SW_RESTORE = 9;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;

    private delegate bool EnumWindowsCallback(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    public static bool IsHungAppWindow(IntPtr hWnd) => IsWindow(hWnd) && NativeIsHungAppWindow(hWnd);

    [DllImport("user32.dll", EntryPoint = "IsHungAppWindow")]
    private static extern bool NativeIsHungAppWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    public static bool TryGetWindowProcessId(IntPtr hWnd, out int processId)
    {
        processId = 0;
        if (!IsWindow(hWnd))
            return false;

        GetWindowThreadProcessId(hWnd, out uint pid);
        processId = unchecked((int)pid);
        return processId > 0;
    }

    public static bool TryPostClose(IntPtr hWnd)
    {
        if (!IsWindow(hWnd))
            return false;

        return PostMessage(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public static WindowCandidate? FindReplacementMapWindow(
        int protectedPagePid, IntPtr oldMapHandle, int minimumWidth)
    {
        var candidates = FindSeafightWindows();
        WindowCandidate? best = null;
        long bestArea = 0;

        foreach (var candidate in candidates)
        {
            if (!candidate.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase))
                continue;
            if (candidate.ProcessId == protectedPagePid || candidate.Handle == oldMapHandle)
                continue;
            if (candidate.Width < minimumWidth || candidate.Height < 500)
                continue;

            long area = (long)candidate.Width * candidate.Height;
            if (area > bestArea)
            {
                best = candidate;
                bestArea = area;
            }
        }

        return best;
    }

    public static async Task<bool> ClickWindowRelativeAsync(
        IntPtr hWnd, double relativeX, double relativeY)
    {
        if (relativeX <= 0 || relativeX >= 1 || relativeY <= 0 || relativeY >= 1)
            return false;
        if (!IsWindow(hWnd) || !GetCursorPos(out POINT originalCursor))
            return false;

        try
        {
            ShowWindow(hWnd, SW_RESTORE);
            SetForegroundWindow(hWnd);
            await Task.Delay(500);

            if (!IsWindow(hWnd) || GetForegroundWindow() != hWnd)
                return false;

            if (!GetWindowRect(hWnd, out RECT rect))
                return false;

            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            if (width < 300 || height < 300)
                return false;

            int x = rect.Left + (int)Math.Round(width * relativeX);
            int y = rect.Top + (int)Math.Round(height * relativeY);

            if (!SetCursorPos(x, y))
                return false;

            await Task.Delay(150);
            if (GetForegroundWindow() != hWnd)
                return false;

            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(70);
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(150);
            return true;
        }
        finally
        {
            SetCursorPos(originalCursor.X, originalCursor.Y);
        }
    }

    public static List<WindowCandidate> FindSeafightWindows()
    {
        var found = new List<WindowCandidate>();

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
                return true;

            int length = GetWindowTextLength(hWnd);
            if (length <= 0)
                return true;

            var titleBuffer = new StringBuilder(length + 1);
            GetWindowText(hWnd, titleBuffer, titleBuffer.Capacity);
            string title = titleBuffer.ToString().Trim();

            if (title.Length == 0 ||
                !title.Contains("Seafight", StringComparison.OrdinalIgnoreCase))
                return true;

            GetWindowThreadProcessId(hWnd, out uint pidValue);
            int pid = unchecked((int)pidValue);
            string processName = "Inconnu";
            long processStartTimeUtcTicks = 0;

            try
            {
                using Process process = Process.GetProcessById(pid);
                processName = process.ProcessName;
                processStartTimeUtcTicks = process.StartTime.ToUniversalTime().Ticks;
            }
            catch { }

            if (!GetWindowRect(hWnd, out RECT rect))
                return true;

            found.Add(new WindowCandidate
            {
                Handle = hWnd,
                ProcessId = pid,
                ProcessName = processName,
                Title = title,
                X = rect.Left,
                Y = rect.Top,
                Width = Math.Max(0, rect.Right - rect.Left),
                Height = Math.Max(0, rect.Bottom - rect.Top),
                ProcessStartTimeUtcTicks = processStartTimeUtcTicks
            });

            return true;
        }, IntPtr.Zero);

        found.Sort((a, b) =>
        {
            long areaA = (long)a.Width * a.Height;
            long areaB = (long)b.Width * b.Height;
            return areaB.CompareTo(areaA);
        });

        return found;
    }
}