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
    public int InitialShowCommand { get; init; } = 1;

    public string DisplayLabel =>
        $"{Title} | {ProcessName} (PID {ProcessId}) | {Width}×{Height} | X:{X} Y:{Y}";

    public override string ToString() => DisplayLabel;
}

public static class WindowScanner
{
    private const uint WM_CLOSE = 0x0010;
    private const int SW_SHOWNORMAL = 1;
    private const int SW_MAXIMIZE = 3;
    private const int SW_MINIMIZE = 6;
    private const int SW_RESTORE = 9;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT
    {
        public uint length;
        public uint flags;
        public uint showCmd;
        public POINT ptMinPosition;
        public POINT ptMaxPosition;
        public RECT rcNormalPosition;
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
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT placement);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT placement);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hWnd);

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
        int protectedPagePid,
        int oldMapPid,
        long oldMapProcessStartTimeUtcTicks,
        IntPtr oldMapHandle,
        int minimumWidth)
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

            // Do not mistake another window belonging to the old process instance
            // for the newly launched game window. A reused PID is allowed only
            // when its process start time is different.
            if (candidate.ProcessId == oldMapPid &&
                candidate.ProcessStartTimeUtcTicks == oldMapProcessStartTimeUtcTicks)
                continue;

            // Fail closed if Windows could not provide a stable process identity.
            if (candidate.ProcessStartTimeUtcTicks <= 0)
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

    public static async Task<bool> RestoreWindowPositionAfterStartupAsync(
        IntPtr hWnd,
        int expectedProcessId,
        long expectedProcessStartTimeUtcTicks,
        int x,
        int y,
        int width,
        int height,
        int initialShowCommand = SW_SHOWNORMAL)
    {
        if (!IsExpectedSeafightWindow(hWnd, expectedProcessId, expectedProcessStartTimeUtcTicks))
            return false;

        int targetWidth = Math.Max(300, width);
        int targetHeight = Math.Max(300, height);

        // Seafight peut appliquer son plein écran / sa taille de démarrage quelques
        // centaines de ms après la création de la fenêtre. On attend donc que son
        // initialisation soit terminée puis on réapplique la position plusieurs fois.
        // La dernière application est volontairement faite après un délai supplémentaire.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await Task.Delay(attempt == 0 ? 1800 : 700);

            if (!IsExpectedSeafightWindow(hWnd, expectedProcessId, expectedProcessStartTimeUtcTicks))
                return false;

            // Pour la disposition habituelle de Casualidad, la carte doit rester
            // une fenêtre normale à gauche. On ne remet en plein écran que si la
            // fenêtre était réellement maximisée avant le crash.
            ShowWindow(hWnd, initialShowCommand == SW_MAXIMIZE ? SW_SHOWNORMAL : SW_SHOWNORMAL);

            if (!SetWindowPos(
                    hWnd,
                    IntPtr.Zero,
                    x,
                    y,
                    targetWidth,
                    targetHeight,
                    SWP_NOZORDER | SWP_NOACTIVATE))
                continue;

            if (initialShowCommand == SW_MAXIMIZE)
            {
                ShowWindow(hWnd, SW_MAXIMIZE);
                return true;
            }

            if (GetWindowRect(hWnd, out RECT restored))
            {
                int restoredWidth = restored.Right - restored.Left;
                int restoredHeight = restored.Bottom - restored.Top;

                if (restored.Left == x &&
                    restored.Top == y &&
                    restoredWidth == targetWidth &&
                    restoredHeight == targetHeight)
                {
                    // Laisse à Seafight un court instant pour appliquer ses propres
                    // paramètres, puis vérifie une dernière fois que la fenêtre n'a
                    // pas été remise en plein écran.
                    await Task.Delay(350);

                    if (!GetWindowRect(hWnd, out RECT finalRect))
                        return false;

                    if (finalRect.Left == x &&
                        finalRect.Top == y &&
                        finalRect.Right - finalRect.Left == targetWidth &&
                        finalRect.Bottom - finalRect.Top == targetHeight)
                        return true;
                }
            }
        }

        return false;
    }

    // Compatibilité avec les appels existants.
    public static bool TryRestoreWindowPosition(
        IntPtr hWnd,
        int expectedProcessId,
        long expectedProcessStartTimeUtcTicks,
        int x,
        int y,
        int width,
        int height,
        int initialShowCommand = SW_SHOWNORMAL)
    {
        if (!IsExpectedSeafightWindow(hWnd, expectedProcessId, expectedProcessStartTimeUtcTicks))
            return false;

        ShowWindow(hWnd, SW_SHOWNORMAL);

        return SetWindowPos(
            hWnd,
            IntPtr.Zero,
            x,
            y,
            Math.Max(300, width),
            Math.Max(300, height),
            SWP_NOZORDER | SWP_NOACTIVATE);
    }

    public static async Task<bool> ClickWindowRelativeAsync(
        IntPtr hWnd,
        int expectedProcessId,
        long expectedProcessStartTimeUtcTicks,
        double relativeX,
        double relativeY)
    {
        if (relativeX <= 0 || relativeX >= 1 || relativeY <= 0 || relativeY >= 1)
            return false;
        if (!IsExpectedSeafightWindow(hWnd, expectedProcessId, expectedProcessStartTimeUtcTicks) ||
            !GetCursorPos(out POINT originalCursor))
            return false;

        try
        {
            ShowWindow(hWnd, SW_RESTORE);

            // Windows peut refuser SetForegroundWindow depuis un autre processus.
            // On attache temporairement le thread UI de Casualidad au thread Seafight
            // pour obtenir le droit d'activer la page protégée.
            uint currentThreadId = GetCurrentThreadId();
            uint targetThreadId = GetWindowThreadProcessId(hWnd, IntPtr.Zero);
            bool attached = targetThreadId != 0 &&
                            targetThreadId != currentThreadId &&
                            AttachThreadInput(currentThreadId, targetThreadId, true);

            try
            {
                BringWindowToTop(hWnd);
                SetForegroundWindow(hWnd);
                SetFocus(hWnd);
                await Task.Delay(500);

                if (GetForegroundWindow() != hWnd ||
                    !IsExpectedSeafightWindow(hWnd, expectedProcessId, expectedProcessStartTimeUtcTicks))
                    return false;
            }
            finally
            {
                if (attached)
                    AttachThreadInput(currentThreadId, targetThreadId, false);
            }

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
            if (GetForegroundWindow() != hWnd ||
                !IsExpectedSeafightWindow(hWnd, expectedProcessId, expectedProcessStartTimeUtcTicks))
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

    private static bool IsExpectedSeafightWindow(
        IntPtr hWnd, int expectedProcessId, long expectedProcessStartTimeUtcTicks)
    {
        if (expectedProcessStartTimeUtcTicks <= 0 ||
            !TryGetWindowProcessId(hWnd, out int currentProcessId) ||
            currentProcessId != expectedProcessId)
            return false;

        try
        {
            using Process process = Process.GetProcessById(expectedProcessId);
            return !process.HasExited &&
                   process.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase) &&
                   process.StartTime.ToUniversalTime().Ticks == expectedProcessStartTimeUtcTicks;
        }
        catch
        {
            return false;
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

            var placement = new WINDOWPLACEMENT
            {
                length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>()
            };
            int initialShowCommand = SW_SHOWNORMAL;
            if (GetWindowPlacement(hWnd, ref placement))
                initialShowCommand = unchecked((int)placement.showCmd);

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
                ProcessStartTimeUtcTicks = processStartTimeUtcTicks,
                InitialShowCommand = initialShowCommand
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