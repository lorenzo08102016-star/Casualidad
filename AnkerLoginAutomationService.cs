using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Casualidad;

/// <summary>
/// Automates the documented Anker login sequence on the user-selected Seafight window.
/// Password bytes are supplied only from the local DPAPI store and are never logged.
/// </summary>
public static class AnkerLoginAutomationService
{
    private const int SwRestore = 9;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint InputKeyboard = 1;
    private const uint KeyEventUnicode = 0x0004;
    private const uint KeyEventKeyUp = 0x0002;

    // Relative positions from the user's supplied 1080x890 Seafight screenshots.
    private const double CookieAcceptX = 0.90;
    private const double CookieAcceptY = 0.95;
    private const double UsernameFieldX = 0.50;
    private const double UsernameFieldY = 0.43;
    private const double FirstSavedAccountX = 0.18;
    private const double FirstSavedAccountY = 0.47;
    private const double PasswordFieldX = 0.51;
    private const double PasswordFieldY = 0.517;
    private const double UnlockButtonX = 0.575;
    private const double UnlockButtonY = 0.647;
    private const double LoginButtonX = 0.505;
    private const double LoginButtonY = 0.618;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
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
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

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

    public static async Task UnlockAndConnectAsync(
        WindowCandidate window,
        char[] masterPassword,
        string accountName,
        bool acceptCookies,
        bool clickConnect)
    {
        if (masterPassword is null || masterPassword.Length == 0)
            throw new ArgumentException("Aucun mot de passe principal Anker enregistré.", nameof(masterPassword));

        if (string.IsNullOrWhiteSpace(accountName))
            throw new ArgumentException("Indique le nom du compte à sélectionner dans le coffre Anker.", nameof(accountName));

        if (!IsExpectedWindow(window))
            throw new InvalidOperationException("La fenêtre Seafight détectée a changé ou n'est plus disponible. Relance Anker depuis Casualidad.");

        ShowWindow(window.Handle, SwRestore);
        SetForegroundWindow(window.Handle);
        await Task.Delay(500);

        if (GetForegroundWindow() != window.Handle || !IsExpectedWindow(window))
            throw new InvalidOperationException("Impossible d'activer la bonne fenêtre Seafight. Aucun clic ni mot de passe n'a été envoyé.");

        if (!GetWindowRect(window.Handle, out NativeRect rect))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de lire la taille de la fenêtre Seafight.");

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width < 700 || height < 500)
            throw new InvalidOperationException("La fenêtre Seafight est trop petite pour les positions détectées. Agrandis-la puis réessaie.");

        if (!GetCursorPos(out Point originalCursor))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de mémoriser la position de la souris.");

        try
        {
            if (acceptCookies)
            {
                bool privacyBannerDetected =
                    ContainsAccessibleText(window.Handle, "J'ACCEPTE") ||
                    ContainsAccessibleText(window.Handle, "Le respect de votre vie privée");

                if (privacyBannerDetected)
                {
                    bool clickedAccept = TryClickAccessibleText(window.Handle, "J'ACCEPTE");
                    if (!clickedAccept)
                        await ClickRelativeAsync(window, rect, CookieAcceptX, CookieAcceptY);

                    await Task.Delay(1600);
                }
            }

            // Anker exposes its saved-credential vault from the Username field.
            if (!GetWindowRect(window.Handle, out rect))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la fenêtre Seafight.");

            await ClickRelativeAsync(window, rect, UsernameFieldX, UsernameFieldY);
            await Task.Delay(450);

            // Prefer the accessible account label. The coordinate fallback corresponds
            // to the first saved-account row shown in the user's screenshot.
            bool accountClicked = TryClickAccessibleText(window.Handle, accountName);
            if (!accountClicked)
            {
                if (!GetWindowRect(window.Handle, out rect))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la liste des comptes Anker.");

                await ClickRelativeAsync(window, rect, FirstSavedAccountX, FirstSavedAccountY);
            }

            // Do not type the master password unless the expected Anker prompt is visible.
            bool masterPromptDetected = await WaitForAccessibleTextAsync(
                window.Handle, "Mot de passe principal", TimeSpan.FromSeconds(5));

            if (!masterPromptDetected)
                throw new InvalidOperationException(
                    "Le compte « " + accountName + " » a été ciblé, mais la fenêtre « Mot de passe principal » n'a pas été détectée. Vérifie la liste « Mes identifiants » et le nom du compte, puis réessaie. Aucun mot de passe n'a été saisi.");

            if (!GetWindowRect(window.Handle, out rect))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la fenêtre du coffre Anker.");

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

                if (!GetWindowRect(window.Handle, out NativeRect refreshedRect))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la fenêtre Seafight.");

                await ClickRelativeAsync(window, refreshedRect, LoginButtonX, LoginButtonY);
            }
        }
        finally
        {
            SetCursorPos(originalCursor.X, originalCursor.Y);
        }
    }

    private static bool ContainsAccessibleText(IntPtr handle, string expectedText) =>
        FindAccessibleElement(handle, expectedText, out _);

    private static bool TryClickAccessibleText(IntPtr handle, string expectedText)
    {
        if (!FindAccessibleElement(handle, expectedText, out AutomationElement? element) ||
            element is null)
            return false;

        try
        {
            var bounds = element.Current.BoundingRectangle;
            if (bounds.IsEmpty || bounds.Width < 2 || bounds.Height < 2)
                return false;

            int x = (int)Math.Round(bounds.Left + bounds.Width / 2);
            int y = (int)Math.Round(bounds.Top + bounds.Height / 2);
            return ClickScreenPoint(x, y);
        }
        catch
        {
            return false;
        }
    }

    private static bool FindAccessibleElement(
        IntPtr handle, string expectedText, out AutomationElement? bestElement)
    {
        bestElement = null;
        try
        {
            AutomationElement root = AutomationElement.FromHandle(handle);
            AutomationElementCollection elements =
                root.FindAll(TreeScope.Descendants, Condition.TrueCondition);

            double bestArea = double.MaxValue;
            foreach (AutomationElement element in elements)
            {
                try
                {
                    string name = element.Current.Name ?? string.Empty;
                    if (name.Length == 0 ||
                        !name.Contains(expectedText, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (element.Current.IsOffscreen)
                        continue;

                    var bounds = element.Current.BoundingRectangle;
                    if (bounds.IsEmpty || bounds.Width < 2 || bounds.Height < 2)
                        continue;

                    double area = bounds.Width * bounds.Height;
                    bool isButton = element.Current.ControlType == ControlType.Button;

                    if (bestElement is null ||
                        (isButton && bestElement.Current.ControlType != ControlType.Button) ||
                        (isButton == (bestElement.Current.ControlType == ControlType.Button) && area < bestArea))
                    {
                        bestElement = element;
                        bestArea = area;
                    }
                }
                catch { }
            }

            return bestElement is not null;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> WaitForAccessibleTextAsync(
        IntPtr handle, string expectedText, TimeSpan timeout)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < timeout)
        {
            if (!IsWindow(handle))
                return false;

            if (ContainsAccessibleText(handle, expectedText))
                return true;

            await Task.Delay(250);
        }

        return false;
    }

    private static bool ClickScreenPoint(int x, int y)
    {
        if (!SetCursorPos(x, y))
            return false;

        mouse_event(MouseLeftDown, 0, 0, 0, UIntPtr.Zero);
        mouse_event(MouseLeftUp, 0, 0, 0, UIntPtr.Zero);
        return true;
    }

    private static async Task ClickRelativeAsync(
        WindowCandidate window, NativeRect rect, double relativeX, double relativeY)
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
