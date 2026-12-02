using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using MessageBoxResult = System.Windows.MessageBoxResult;
using System.Windows.Automation;

namespace Casualidad;

/// <summary>
/// Automates Anker's login screens on the exact Seafight window launched by Casualidad.
/// Cookie consent is clicked only when its white panel and blue accept button are visually detected.
/// </summary>
public static class AnkerLoginAutomationService
{
    private const int SwRestore = 9;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint InputKeyboard = 1;
    private const uint KeyEventUnicode = 0x0004;
    private const uint KeyEventKeyUp = 0x0002;

    // Relative to the outer Seafight window; calibrated against the supplied screenshots.
    private const double CookieAcceptX = 0.905;
    private const double CookieAcceptY = 0.95;
    private const double UsernameFieldX = 0.50;
    private const double UsernameFieldY = 0.43;
    private const double SavedAccountX = 0.17;
    private const double SavedAccountY = 0.467;
    private const double PasswordFieldX = 0.51;
    private const double PasswordFieldY = 0.522;
    private const double UnlockButtonX = 0.575;
    private const double UnlockButtonY = 0.65;
    private const double LoginButtonX = 0.505;
    private const double LoginButtonY = 0.62;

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

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(IntPtr hdc, int x, int y);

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
                int acceptedBanners = await WaitForCookieBannersDuringWindowAsync(
                    window, TimeSpan.FromSeconds(15), "au démarrage");
                if (acceptedBanners > 0)
                    await Task.Delay(500);
            }

            // Seafight now presents an hCaptcha human-verification checkbox before login.
            // The user must complete this step manually; Casualidad only resumes afterward.
            if (clickConnect)
            {
                MessageBoxResult verification = MessageBox.Show(
                    "Seafight demande maintenant une vérification « Je suis un humain »." +
                    Environment.NewLine + Environment.NewLine +
                    "Dans la fenêtre Seafight, clique toi-même sur la case hCaptcha." +
                    Environment.NewLine +
                    "Une fois la case cochée, clique sur OK ici : Casualidad reprendra alors la connexion automatiquement." +
                    Environment.NewLine + Environment.NewLine +
                    "Casualidad ne clique pas et ne résout pas le contrôle à ta place.",
                    "Vérification humaine Seafight",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Information);

                if (verification != MessageBoxResult.OK)
                    throw new OperationCanceledException(
                        "Connexion mise en pause : la vérification humaine Seafight n'a pas été confirmée.");

                if (!IsExpectedWindow(window))
                    throw new InvalidOperationException(
                        "La fenêtre Seafight a changé pendant la vérification humaine. Relance la connexion.");

                ShowWindow(window.Handle, SwRestore);
                SetForegroundWindow(window.Handle);
                await Task.Delay(350);

                if (GetForegroundWindow() != window.Handle || !IsExpectedWindow(window))
                    throw new InvalidOperationException(
                        "Impossible de reprendre la bonne fenêtre Seafight après la vérification humaine.");
            }

            if (!GetWindowRect(window.Handle, out rect))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la fenêtre Seafight.");

            // Clicking Username opens Anker's saved-credentials vault.
            await ClickRelativeAsync(window, rect, UsernameFieldX, UsernameFieldY);
            await Task.Delay(500);

            // Try the named account in the accessibility tree first; use the saved row
            // position only if the embedded web client does not expose accessible text.
            bool accountClicked = TryClickAccessibleText(window.Handle, accountName);
            if (!accountClicked)
            {
                if (!GetWindowRect(window.Handle, out rect))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la liste des comptes Anker.");

                await ClickRelativeAsync(window, rect, SavedAccountX, SavedAccountY);
            }

            bool masterPromptDetected = await WaitForMasterPasswordPromptAsync(
                window.Handle, TimeSpan.FromSeconds(7));

            if (!masterPromptDetected)
                throw new InvalidOperationException(
                    "Le compte « " + accountName + " » a été ciblé, mais la fenêtre « Mot de passe principal » n'a pas été détectée. Vérifie que le compte apparaît bien dans « Mes identifiants » et que la fenêtre Anker est au premier plan. Aucun mot de passe n'a été saisi.");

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

                // After the account connection, Seafight can render a second privacy
                // banner a little later than the first one. Watch briefly for it and
                // process any additional banners before declaring auto-login complete.
                await WaitForPostConnectionCookieBannersAsync(window);
            }
        }
        finally
        {
            SetCursorPos(originalCursor.X, originalCursor.Y);
        }
    }


    /// <summary>
    /// Detects and accepts the privacy banner on the exact verified Seafight window.
    /// The click is issued only when that window is still in the foreground.
    /// </summary>
    public static async Task<bool> TryAcceptPrivacyBannerAsync(WindowCandidate window)
    {
        if (!IsExpectedWindow(window) || GetForegroundWindow() != window.Handle)
            return false;

        if (!IsCookieBannerVisible(window.Handle))
            return false;

        if (!GetWindowRect(window.Handle, out NativeRect rect) ||
            !GetCursorPos(out Point originalCursor))
            return false;

        try
        {
            await ClickRelativeAsync(window, rect, CookieAcceptX, CookieAcceptY);
            return await WaitUntilCookieBannerDismissedAsync(
                window.Handle, TimeSpan.FromSeconds(5));
        }
        finally
        {
            SetCursorPos(originalCursor.X, originalCursor.Y);
        }
    }

    private static bool IsCookieBannerVisible(IntPtr handle)
    {
        if (!GetWindowRect(handle, out NativeRect rect))
            return false;

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width < 700 || height < 500)
            return false;

        // The current Seafight privacy banner is a large white lower panel
        // with a blue accept button in its lower-right corner.
        uint body = ReadScreenPixel(
            rect.Left + (int)Math.Round(width * 0.50),
            rect.Top + (int)Math.Round(height * 0.80));
        uint button = ReadScreenPixel(
            rect.Left + (int)Math.Round(width * CookieAcceptX),
            rect.Top + (int)Math.Round(height * CookieAcceptY));

        return IsNearWhite(body) && IsConsentBlue(button);
    }

    private static async Task WaitForPostConnectionCookieBannersAsync(WindowCandidate window)
    {
        await WaitForCookieBannersDuringWindowAsync(
            window, TimeSpan.FromSeconds(15), "après la connexion");
    }

    private static async Task<int> WaitForCookieBannersDuringWindowAsync(
        WindowCandidate window, TimeSpan duration, string phase)
    {
        var timer = Stopwatch.StartNew();
        int acceptedTotal = 0;

        while (timer.Elapsed < duration)
        {
            if (!IsExpectedWindow(window) || GetForegroundWindow() != window.Handle)
                throw new InvalidOperationException(
                    "La fenêtre Seafight a changé pendant la surveillance du bandeau " + phase + ".");

            if (IsCookieBannerVisible(window.Handle))
            {
                acceptedTotal += await DismissAllCookieBannersAsync(window);
                // Do not leave the priority window after the first banner.
                // Keep scanning in case Seafight renders another one later.
            }

            await Task.Delay(250);
        }

        // Final check at the end of the 30-second window.
        if (IsCookieBannerVisible(window.Handle))
            acceptedTotal += await DismissAllCookieBannersAsync(window);

        return acceptedTotal;
    }

    private static async Task<int> DismissAllCookieBannersAsync(WindowCandidate window)
    {
        const int maximumBanners = 4;
        const int stableAbsenceChecks = 3;
        int acceptedCount = 0;
        int absenceChecks = 0;
        var totalTimer = Stopwatch.StartNew();

        // Seafight may show another privacy panel shortly after the previous one closes.
        // Require a short stable period with no panel before moving to the login form.
        while (totalTimer.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (!IsExpectedWindow(window) || GetForegroundWindow() != window.Handle)
                throw new InvalidOperationException("La fenêtre Seafight a changé pendant le traitement des cookies. Aucun clic supplémentaire n'a été envoyé.");

            if (!IsCookieBannerVisible(window.Handle))
            {
                absenceChecks++;
                if (absenceChecks >= stableAbsenceChecks)
                    return acceptedCount;

                await Task.Delay(500);
                continue;
            }

            absenceChecks = 0;
            if (acceptedCount >= maximumBanners)
                throw new InvalidOperationException("Plus de quatre bandeaux de confidentialité successifs ont été détectés. Arrêt de sécurité : termine les suivants manuellement.");

            if (!GetWindowRect(window.Handle, out NativeRect currentRect))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de relire la fenêtre Seafight avant d'accepter le bandeau.");

            await ClickRelativeAsync(window, currentRect, CookieAcceptX, CookieAcceptY);
            acceptedCount++;

            bool dismissed = await WaitUntilCookieBannerDismissedAsync(
                window.Handle, TimeSpan.FromSeconds(8));

            if (!dismissed)
                throw new InvalidOperationException("Le bandeau de confidentialité n'a pas disparu après le clic « J'ACCEPTE ». Termine-le manuellement, puis relance l'ouverture du coffre.");

            // Allow a subsequent panel to render before checking again.
            await Task.Delay(800);
        }

        if (IsCookieBannerVisible(window.Handle))
            throw new InvalidOperationException("La séquence des bandeaux de confidentialité n'est pas terminée. Termine le bandeau restant manuellement et réessaie.");

        return acceptedCount;
    }

    private static async Task<bool> WaitUntilCookieBannerDismissedAsync(IntPtr handle, TimeSpan timeout)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < timeout)
        {
            if (!IsWindow(handle))
                return false;

            if (!IsCookieBannerVisible(handle))
                return true;

            await Task.Delay(250);
        }

        return !IsCookieBannerVisible(handle);
    }

    private static bool IsMasterPasswordPromptVisible(IntPtr handle)
    {
        if (!GetWindowRect(handle, out NativeRect rect))
            return false;

        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width < 700 || height < 500)
            return false;

        // The Anker master-password dialog in the supplied screenshots
        // has a light input field near the centre and a dark header above it.
        uint input = ReadScreenPixel(
            rect.Left + (int)Math.Round(width * PasswordFieldX),
            rect.Top + (int)Math.Round(height * PasswordFieldY));
        uint header = ReadScreenPixel(
            rect.Left + (int)Math.Round(width * 0.50),
            rect.Top + (int)Math.Round(height * 0.42));

        return IsNearWhite(input) && IsDark(header);
    }

    private static async Task<bool> WaitForMasterPasswordPromptAsync(IntPtr handle, TimeSpan timeout)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < timeout)
        {
            if (!IsWindow(handle))
                return false;

            if (ContainsAccessibleText(handle, "Mot de passe principal") ||
                IsMasterPasswordPromptVisible(handle))
                return true;

            await Task.Delay(250);
        }

        return false;
    }

    private static uint ReadScreenPixel(int x, int y)
    {
        IntPtr hdc = GetDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
            return 0xFFFFFFFF;

        try
        {
            return GetPixel(hdc, x, y);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, hdc);
        }
    }

    private static bool IsNearWhite(uint color)
    {
        if (color == 0xFFFFFFFF)
            return false;

        int red = (int)(color & 0xFF);
        int green = (int)((color >> 8) & 0xFF);
        int blue = (int)((color >> 16) & 0xFF);
        return red >= 225 && green >= 225 && blue >= 225;
    }

    private static bool IsConsentBlue(uint color)
    {
        if (color == 0xFFFFFFFF)
            return false;

        int red = (int)(color & 0xFF);
        int green = (int)((color >> 8) & 0xFF);
        int blue = (int)((color >> 16) & 0xFF);
        return red <= 80 && green >= 65 && green <= 165 && blue >= 130;
    }

    private static bool IsDark(uint color)
    {
        if (color == 0xFFFFFFFF)
            return false;

        int red = (int)(color & 0xFF);
        int green = (int)((color >> 8) & 0xFF);
        int blue = (int)((color >> 16) & 0xFF);
        return red < 70 && green < 70 && blue < 70;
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
