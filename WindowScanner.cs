using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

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
    public string DisplayLabel => $"{Title} | {ProcessName} (PID {ProcessId}) | {Width}×{Height} | X:{X} Y:{Y}";

    public override string ToString() => DisplayLabel;
}

public static class WindowScanner
{
    private delegate bool EnumWindowsCallback(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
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

    [DllImport("user32.dll")]
    public static extern bool IsHungAppWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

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

            try
            {
                using Process process = Process.GetProcessById(pid);
                processName = process.ProcessName;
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
                Height = Math.Max(0, rect.Bottom - rect.Top)
            });

            return true;
        }, IntPtr.Zero);

        found.Sort((a, b) =>
        {
            int areaA = a.Width * a.Height;
            int areaB = b.Width * b.Height;
            return areaB.CompareTo(areaA);
        });

        return found;
    }
}