using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Casualidad;

/// <summary>
/// Sends the Anker master password only to the verified Seafight login window.
/// Coordinates are based on the user's supplied Anker login screenshots.
/// This routine is user-triggered after the master-password dialog is visible.
/// </summary>
public static class AnkerLoginAutomationService
{
    private const int SwRestore = 9;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint InputKeyboard = 1;
    private const uint KeyEventUnicode = 0x0004;
    private const uint KeyEventKeyUp = 0x0002;

    // Relative to the full Seafight window, matching the supplied screenshots.
    private const double PasswordFieldX = 0.51;
    private const double PasswordFieldY = 0.517;
    private const double UnlockButtonX = 0.575;
    private const double UnlockButtonY = 0.647;
    private const double LoginButtonX = 0.505;
    private const double LoginButtonY = 0.618;

    private delegate bool EnumWindowsCallback(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int DeltaX;
        public int DeltaY;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        public uint Type;
        public InputUnion Data;
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint inputCount, NativeInput[] inputs, int size);

    public static async Task UnlockAndConnectAsync(WindowCandidate window, char[] masterPassword, bool clickConnect)
    {
        if (masterPassword is null || masterPassword.Length == 0)
            throw new ArgumentException("Aucun mot de passe principal Anker enregistré.", nameof(masterPassword));

        if (!IsExpectedWindow(window))
            throw new InvalidOperationException("La fenêtre Seafight détectée a changé ou n'est plus disponible. Relance Anker depuis Casualidad.");

        ShowWindow(window.Handle, SwRestore);
        SetForegroundWindow(window.Handle);
        await Task.Delay(500);

        if (GetForegroundWindow() != window.Handle || !IsExpectedWindow(window))
            throw new InvalidOperationException("Impossible d'activer la bonne fenêtre Seafight. Aucun mot de passe n'a été saisi.");

        if (!GetWindowRect(window.Handle, out Rect rect))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de lire la taille de la fenêtre Seafight.");

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width < 700 || height < 500)
            throw new InvalidOperationException("La fenêtre Seafight est trop petite pour utiliser les positions du dialogue Anker. Agrandis-la puis réessaie.");

        if (!GetCursorPos(out Point originalCursor))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de mémoriser la position de la souris.");

        try
        {
            await ClickRelativeAsync(window, rect, PasswordFieldX, PasswordFieldY);
            await Task.Delay(120);
            SendUnicodeText(masterPassword);
            await Task.Delay(250);

            if (!IsExpectedWindow(window) || GetForegroundWindow() != window.Handle)
                throw new InvalidOperationException("La fenêtre Seafight a changé pendant la saisie. Aucune validation n'a été envoyée.");

            await ClickRelativeAsync(window, rect, UnlockButtonX, UnlockButtonY);
            await Task.Delay(2200);

            if (clickConnect)
            {
                if (!IsExpectedWindow(window) || GetForegroundWindow() != window.Handle)
                    throw new InvalidOperationException("La fenêtre Seafight a changé après le déverrouillage. Le bouton Connexion n'a pas été cliqué.");

                if (!GetWindowRect(window.Handle, out Rect refreshedRect))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la fenêtre Seafight.");

                await ClickRelativeAsync(window, refreshedRect, LoginButtonX, LoginButtonY);
            }
        }
        finally
        {
            SetCursorPos(originalCursor.X, originalCursor.Y);
        }
    }

    private static async Task ClickRelativeAsync(WindowCandidate window, Rect rect, double relativeX, double relativeY)
    {
        if (!IsExpectedWindow(window) || GetForegroundWindow() != window.Handle)
            throw new InvalidOperationException("La fenêtre Seafight n'est plus celle qui a été détectée.");

        int x = rect.Left + (int)Math.Round((rect.Right - rect.Left) * relativeX);
        int y = rect.Top + (int)Math.Round((rect.Bottom - rect.Top) * relativeY);

        if (!SetCursorPos(x, y))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de positionner la souris sur la fenêtre Anker.");

        await Task.Delay(100);

        if (!IsExpectedWindow(window) || GetForegroundWindow() != window.Handle)
            throw new InvalidOperationException("La fenêtre Seafight a perdu le focus. Aucun clic supplémentaire n'a été envoyé.");

        mouse_event(MouseLeftDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(60);
        mouse_event(MouseLeftUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(140);
    }

    private static void SendUnicodeText(char[] text)
    {
        var inputs = new NativeInput[text.Length * 2];
        int index = 0;

        foreach (char character in text)
        {
            inputs[index++] = new NativeInput
            {
                Type = InputKeyboard,
                Data = new InputUnion
                {
                    Keyboard = new KeyboardInput
                    {
                        ScanCode = character,
                        Flags = KeyEventUnicode
                    }
                }
            };

            inputs[index++] = new NativeInput
            {
                Type = InputKeyboard,
                Data = new InputUnion
                {
                    Keyboard = new KeyboardInput
                    {
                        ScanCode = character,
                        Flags = KeyEventUnicode | KeyEventKeyUp
                    }
                }
            };
        }

        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInput>());
        if (sent != (uint)inputs.Length)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows n'a pas pu saisir tout le mot de passe dans la fenêtre Anker.");
    }

    private static bool IsExpectedWindow(WindowCandidate expected)
    {
        if (!IsWindow(expected.Handle) || !IsWindowVisible(expected.Handle) ||
            !WindowScanner.TryGetWindowProcessId(expected.Handle, out int pid) ||
            pid != expected.ProcessId || expected.ProcessStartTimeUtcTicks <= 0)
            return false;

        int titleLength = GetWindowTextLength(expected.Handle);
        if (titleLength <= 0)
            return false;

        var title = new System.Text.StringBuilder(titleLength + 1);
        GetWindowText(expected.Handle, title, title.Capacity);
        if (!title.ToString().Contains("Seafight", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            using Process process = Process.GetProcessById(expected.ProcessId);
            return !process.HasExited &&
                   process.StartTime.ToUniversalTime().Ticks == expected.ProcessStartTimeUtcTicks;
        }
        catch
        {
            return false;
        }
    }
}
