using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Casualidad;

public partial class MainWindow : Window
{
    private const double PlayButtonRelativeX = 0.64;
    private const double PlayButtonRelativeY = 0.105;
    private const int MapRefreshIntervalMinutes = 25;

    private readonly UpdateService _updates = new();
    private readonly DispatcherTimer _watchTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly AdrenalineGaugeService _adrenalineGauge = new();
    private bool _adrenalineReadInProgress;
    private WindowCandidate? _mapWindow;
    private WindowCandidate? _playWindow;
    private int _hungReadings;
    private bool _checkingForUpdates;
    private bool _loadingWindowChoices;
    private bool _isRecovering;
    private bool _isLaunchingAnker;
    private DateTime _nextMapRestartUtc = DateTime.MinValue;
    private WindowCandidate? _ankerLoginWindow;
    private double _expandedOverlayWidth = 650;
    private double _expandedOverlayHeight = 520;
    private bool _overlayCollapsed;
    private readonly DispatcherTimer _privacyBannerTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private DateTime _startupPrivacyWatchUntil = DateTime.MinValue;
    private DateTime _lastPrivacyCheck = DateTime.MinValue;
    private bool _startupPrivacyWatchActive;
    private bool _privacyClickInProgress;
    private bool _privacyBackgroundMonitoringActive;
    private WindowCandidate? _privacyTargetWindow;

    public MainWindow()
    {
        InitializeComponent();
        Topmost = true;
        VersionText.Text = $"Version : {_updates.CurrentVersion}";
        _watchTimer.Tick += WatchTimer_Tick;
        _privacyBannerTimer.Tick += PrivacyBannerTimer_Tick;
        UpdateStatusText.Text = "Prêt.";
        LoadAnkerPath();
        LoadAnkerMasterPasswordState();
        AddLog("Casualidad démarré.");
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshWindows();
        await CheckForUpdatesAsync(showUpToDateMessage: false);
    }

    private void OverlayTitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            FindVisualParent<Button>(source) is not null)
            return;

        if (e.ClickCount == 2)
        {
            ToggleOverlayCollapse();
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // La fenêtre peut avoir changé d'état pendant le déplacement.
            }
        }
    }

    private void OverlayOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OverlayTitleBar is null)
            return;

        double opacity = Math.Clamp(e.NewValue / 100.0, 0.01, 1.0);
        OverlayTitleBar.Opacity = opacity;

        if (OverlayOpacityValueText is not null)
            OverlayOpacityValueText.Text = $"{Math.Round(e.NewValue):0} %";
    }

    private void MinimizeOverlayButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void CollapseOverlayButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleOverlayCollapse();
    }

    private void CloseOverlayButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleOverlayCollapse()
    {
        if (!_overlayCollapsed)
        {
            // Barre compacte : même ordre de grandeur que la barre Anker de référence.
            _expandedOverlayWidth = Math.Max(420, ActualWidth);
            _expandedOverlayHeight = Math.Max(300, ActualHeight);

            MainContentGrid.Visibility = Visibility.Collapsed;
            Width = 185;
            MinWidth = 185;
            MinHeight = 30;
            Height = 30;

            // En mode compact, on garde uniquement le nom de l'application.
            OverlaySubtitleText.Visibility = Visibility.Collapsed;
            MinimizeOverlayButton.Visibility = Visibility.Collapsed;
            CollapseOverlayButton.Content = "▲";

            _overlayCollapsed = true;
            return;
        }

        // Retour à la taille de l'application telle qu'elle était avant le repli.
        MainContentGrid.Visibility = Visibility.Visible;
        OverlaySubtitleText.Visibility = Visibility.Visible;
        MinimizeOverlayButton.Visibility = Visibility.Visible;

        MinWidth = 420;
        MinHeight = 100;
        Width = Math.Max(650, _expandedOverlayWidth);
        Height = Math.Max(520, _expandedOverlayHeight);
        CollapseOverlayButton.Content = "▼";
        _overlayCollapsed = false;
    }

    private static T? FindVisualParent<T>(DependencyObject? child)
        where T : DependencyObject
    {
        DependencyObject? current = child;

        while (current is not null)
        {
            if (current is T match)
                return match;

            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync(showUpToDateMessage: true);
    }

    private async Task CheckForUpdatesAsync(bool showUpToDateMessage)
    {
        if (_checkingForUpdates) return;
        _checkingForUpdates = true;
        UpdateButton.IsEnabled = false;
        UpdateStatusText.Text = "Vérification des mises à jour GitHub…";

        try
        {
            var update = await _updates.CheckAsync();
            if (!update.UpdateAvailable)
            {
                UpdateStatusText.Text = $"Tu utilises la dernière version ({_updates.CurrentVersion}).";
                if (showUpToDateMessage)
                    MessageBox.Show(UpdateStatusText.Text, "Casualidad", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var answer = MessageBox.Show(
                $"Casualidad {update.Version} est disponible.\n\nInstaller cette mise à jour maintenant ?",
                "Mise à jour Casualidad", MessageBoxButton.YesNo, MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes)
            {
                UpdateStatusText.Text = "Téléchargement et vérification du fichier…";
                await _updates.InstallAsync(update);
            }
            else UpdateStatusText.Text = "Mise à jour reportée.";
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "Vérification des mises à jour indisponible.";
            if (showUpToDateMessage)
                MessageBox.Show(ex.Message, "Casualidad - Mise à jour", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _checkingForUpdates = false;
            UpdateButton.IsEnabled = true;
        }
    }


    private void LoadAnkerPath()
    {
        string? path = AnkerLauncherService.LoadSavedPath();
        if (!string.IsNullOrWhiteSpace(path) && AnkerLauncherService.IsValidLauncherPath(path))
        {
            AnkerPathTextBox.Text = path;
            AnkerStatusText.Text = "Anker est configuré. Tu peux le lancer directement.";
        }
        else
        {
            AnkerPathTextBox.Text = "Aucun programme sélectionné.";
            AnkerStatusText.Text = "Choisis Anker.exe ou son raccourci Windows pour commencer.";
        }
    }

    private void LoadAnkerMasterPasswordState()
    {
        if (!AnkerCredentialService.HasSavedMasterPassword)
        {
            AnkerMasterPasswordStatusText.Text = "Aucun mot de passe principal enregistré.";
            UnlockAnkerButton.IsEnabled = false;
            return;
        }

        char[]? test = AnkerCredentialService.LoadMasterPassword();
        if (test is null)
        {
            AnkerMasterPasswordStatusText.Text = "Le mot de passe enregistré ne peut pas être déchiffré avec cette session Windows. Saisis-le à nouveau.";
            UnlockAnkerButton.IsEnabled = false;
            return;
        }

        Array.Clear(test, 0, test.Length);
        AnkerMasterPasswordStatusText.Text = "Mot de passe principal enregistré et protégé par Windows sur cet appareil.";
        UnlockAnkerButton.IsEnabled = _ankerLoginWindow is not null;
    }

    private void SaveAnkerMasterPassword_Click(object sender, RoutedEventArgs e)
    {
        string password = AnkerMasterPasswordBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            MessageBox.Show("Saisis le mot de passe principal Anker avant de l'enregistrer.",
                "Casualidad - Anker", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            AnkerCredentialService.SaveMasterPassword(password);
            AnkerMasterPasswordBox.Clear();
            LoadAnkerMasterPasswordState();
            AnkerStatusText.Text = "Mot de passe principal enregistré localement. Il est chiffré par Windows.";
            AddLog("Mot de passe principal Anker enregistré dans le stockage DPAPI local.");
        }
        catch (Exception ex)
        {
            AnkerMasterPasswordStatusText.Text = "Impossible d'enregistrer le mot de passe principal.";
            MessageBox.Show(ex.Message, "Casualidad - Anker",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ClearAnkerMasterPassword_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AnkerCredentialService.DeleteMasterPassword();
            AnkerMasterPasswordBox.Clear();
            UnlockAnkerButton.IsEnabled = false;
            AnkerMasterPasswordStatusText.Text = "Mot de passe principal supprimé de cet appareil.";
            AnkerStatusText.Text = "Le stockage local du mot de passe Anker a été effacé.";
            AddLog("Mot de passe principal Anker supprimé du stockage local.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Casualidad - Anker",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ChooseAnker_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Sélectionner Anker",
            Filter = "Anker ou raccourci Windows (*.exe;*.lnk)|*.exe;*.lnk|Tous les fichiers (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            AnkerLauncherService.SavePath(dialog.FileName);
            AnkerPathTextBox.Text = dialog.FileName;
            AnkerStatusText.Text = "Anker est enregistré. Clique sur OUVRIR ANKER pour lancer le client.";
            AddLog("Chemin Anker enregistré : " + dialog.FileName);
        }
        catch (Exception ex)
        {
            AnkerStatusText.Text = "Impossible d'enregistrer le chemin Anker.";
            MessageBox.Show(ex.Message, "Casualidad - Anker",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void LaunchAnker_Click(object sender, RoutedEventArgs e)
    {
        string path = AnkerPathTextBox.Text;
        if (!AnkerLauncherService.IsValidLauncherPath(path))
        {
            MessageBox.Show("Sélectionne d'abord Anker.exe ou son raccourci Windows.",
                "Casualidad - Anker", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_isLaunchingAnker)
            return;

        _isLaunchingAnker = true;
        LaunchAnkerButton.IsEnabled = false;
        UnlockAnkerButton.IsEnabled = false;
        _ankerLoginWindow = null;

        try
        {
            var beforeLaunch = WindowScanner.FindSeafightWindows();
            var existingWindows = new HashSet<(long Handle, int ProcessId, long StartTicks)>(
                beforeLaunch.Select(w => (w.Handle.ToInt64(), w.ProcessId, w.ProcessStartTimeUtcTicks)));

            AnkerLauncherService.Launch(path);
            AnkerStatusText.Text = "Anker lancé. Recherche de sa fenêtre Seafight…";
            AddLog("Anker lancé depuis Casualidad. Détection de la nouvelle fenêtre Seafight.");

            WindowCandidate? found = null;
            for (int second = 0; second < 90; second++)
            {
                var candidates = WindowScanner.FindSeafightWindows()
                    .Where(w => w.Width >= 700 && w.Height >= 500 &&
                                w.ProcessStartTimeUtcTicks > 0 &&
                                !existingWindows.Contains((w.Handle.ToInt64(), w.ProcessId, w.ProcessStartTimeUtcTicks)))
                    .OrderByDescending(w => (long)w.Width * w.Height);

                found = candidates.FirstOrDefault();
                if (found is not null)
                    break;

                if (second > 0 && second % 15 == 0)
                {
                    AnkerStatusText.Text = $"En attente de la fenêtre Seafight… {second}/90 secondes.";
                }

                await Task.Delay(1000);
            }

            _ankerLoginWindow = found;
            if (_ankerLoginWindow is null)
            {
                AnkerStatusText.Text = "Anker a été lancé, mais sa fenêtre Seafight n'a pas été détectée automatiquement. Vérifie que la fenêtre est ouverte, puis relance la détection en relançant Anker.";
                AddLog("Aucune nouvelle fenêtre Seafight n'a été détectée après le lancement d'Anker.");
                return;
            }

            StartPrivacyBannerMonitoring(_ankerLoginWindow, "démarrage de la fenêtre Seafight");
            char[]? savedPassword = AnkerCredentialService.LoadMasterPassword();
            bool hasPassword = savedPassword is not null && savedPassword.Length > 0;
            if (savedPassword is not null)
                Array.Clear(savedPassword, 0, savedPassword.Length);

            UnlockAnkerButton.IsEnabled = hasPassword;
            AnkerStatusText.Text = hasPassword
                ? "Fenêtre Seafight détectée. Clique sur OUVRIR LE COFFRE ET CONNECTER : Casualidad tentera d'accepter la bannière détectée, ouvrira Username et choisira le compte indiqué."
                : "Fenêtre Seafight détectée. Enregistre d'abord ton mot de passe principal Anker dans la zone Sécurité Anker.";
            AddLog($"Fenêtre Seafight Anker détectée (PID {_ankerLoginWindow.ProcessId}).");
        }
        catch (Exception ex)
        {
            AnkerStatusText.Text = "Le lancement ou la détection d'Anker a échoué.";
            MessageBox.Show(ex.Message, "Casualidad - Anker",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _isLaunchingAnker = false;
            LaunchAnkerButton.IsEnabled = true;
        }
    }

    private async void UnlockAnker_Click(object sender, RoutedEventArgs e)
    {
        if (_ankerLoginWindow is null)
        {
            MessageBox.Show("Lance Anker depuis Casualidad avant d'utiliser le déverrouillage automatique.",
                "Casualidad - Anker", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        char[]? masterPassword = AnkerCredentialService.LoadMasterPassword();
        if (masterPassword is null || masterPassword.Length == 0)
        {
            if (masterPassword is not null)
                Array.Clear(masterPassword, 0, masterPassword.Length);

            LoadAnkerMasterPasswordState();
            MessageBox.Show("Le mot de passe principal Anker n'est pas disponible. Enregistre-le à nouveau.",
                "Casualidad - Anker", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        UnlockAnkerButton.IsEnabled = false;
        try
        {
            AnkerStatusText.Text = "Ouverture du coffre Anker et sélection du compte…";
            bool clickConnect = AutoConnectAfterUnlockCheckBox.IsChecked == true;
            bool acceptCookies = AutoAcceptCookiesCheckBox.IsChecked == true;
            string accountName = AnkerAccountNameTextBox.Text.Trim();

            _privacyBannerTimer.Stop();
            _startupPrivacyWatchActive = false;
            _privacyBackgroundMonitoringActive = false;
            _privacyTargetWindow = null;

            await AnkerLoginAutomationService.UnlockAndConnectAsync(
                _ankerLoginWindow, masterPassword, accountName, acceptCookies, clickConnect);

            StartPrivacyBannerBackgroundMonitoring(
                _ankerLoginWindow,
                clickConnect ? "après connexion automatique du compte" : "après ouverture manuelle de la connexion");

            AnkerStatusText.Text = clickConnect
                ? "Mot de passe principal envoyé et clic sur CONNEXION effectué. Vérifie que Seafight ouvre bien ton compte."
                : "Coffre Anker déverrouillé. Clique manuellement sur CONNEXION dans Seafight.";
            AddLog(clickConnect
                ? "Déverrouillage Anker effectué ; clic sur Connexion envoyé."
                : "Déverrouillage Anker effectué ; validation de connexion laissée manuelle.");
        }
        catch (Exception ex)
        {
            AnkerStatusText.Text = "Auto-connexion interrompue. Vérifie que la bannière de confidentialité et le compte « " + AnkerAccountNameTextBox.Text.Trim() + " » sont dans l'état attendu, puis réessaie.";
            MessageBox.Show(ex.Message, "Casualidad - Anker",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            AddLog("Déverrouillage Anker interrompu : " + ex.Message);
        }
        finally
        {
            Array.Clear(masterPassword, 0, masterPassword.Length);
            UnlockAnkerButton.IsEnabled = _ankerLoginWindow is not null &&
                                          AnkerCredentialService.HasSavedMasterPassword;
        }
    }

    private void RefreshWindows_Click(object sender, RoutedEventArgs e) => RefreshWindows();

    private void RefreshWindows()
    {
        if (_watchTimer.IsEnabled)
            StopMonitoring("Actualisation des fenêtres : surveillance mise en pause.");

        _loadingWindowChoices = true;
        var windows = WindowScanner.FindSeafightWindows();
        MapWindowComboBox.ItemsSource = null;
        PlayWindowComboBox.ItemsSource = null;
        MapWindowComboBox.ItemsSource = windows;
        PlayWindowComboBox.ItemsSource = windows;
        _mapWindow = null;
        _playWindow = null;
        MapWindowComboBox.SelectedItem = null;
        PlayWindowComboBox.SelectedItem = null;
        MapWindowDetails.Text = "Aucune fenêtre sélectionnée.";
        PlayWindowDetails.Text = "Aucune fenêtre sélectionnée.";
        _loadingWindowChoices = false;

        AddLog($"Détection terminée : {windows.Count} fenêtre(s) Seafight trouvée(s).");
        WatchdogStatusText.Text = windows.Count == 0
            ? "Aucune fenêtre Seafight trouvée. Ouvre les fenêtres du jeu puis actualise."
            : $"{windows.Count} fenêtre(s) trouvée(s). Sélectionne les deux rôles.";
        WatchdogDetailText.Text = windows.Count == 0
            ? "La recherche utilise le titre de fenêtre contenant « Seafight »."
            : "Vérifie les titres, PID, tailles et positions avant de démarrer.";
    }

    private void WindowSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingWindowChoices || _isRecovering) return;
        _mapWindow = MapWindowComboBox.SelectedItem as WindowCandidate;
        _playWindow = PlayWindowComboBox.SelectedItem as WindowCandidate;
        MapWindowDetails.Text = Describe(_mapWindow);
        PlayWindowDetails.Text = Describe(_playWindow);

        if (!_watchTimer.IsEnabled)
            WatchdogStatusText.Text = _mapWindow is null || _playWindow is null
                ? "Sélectionne la carte et la page Jouer."
                : "Les deux fenêtres sont sélectionnées. Vérifie bien leur rôle.";
    }

    private static string Describe(WindowCandidate? window) =>
        window is null ? "Aucune fenêtre sélectionnée." :
        $"Titre : {window.Title} | Processus : {window.ProcessName} | PID : {window.ProcessId} | Taille : {window.Width}×{window.Height} | Position : {window.X},{window.Y}";

    private void StartWatchButton_Click(object sender, RoutedEventArgs e)
    {
        if (_mapWindow is null)
        {
            MessageBox.Show("Sélectionne d'abord la fenêtre de la carte.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_playWindow is null ||
            !IsSeafightWindowIdentityValid(_mapWindow) ||
            !IsSeafightWindowIdentityValid(_playWindow))
        {
            MessageBox.Show("Une fenêtre a changé ou ne correspond plus au processus Seafight attendu. Actualise la liste.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Warning);
            RefreshWindows();
            return;
        }

        if (_mapWindow.Handle == _playWindow.Handle)
        {
            MessageBox.Show("Sélectionne bien deux fenêtres distinctes : la carte maritime et la page avec le bouton « Jouer ». Elles ne doivent pas être la même fenêtre.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _hungReadings = 0;
        _nextMapRestartUtc = AutoRecoveryCheckBox.IsChecked == true
            ? DateTime.UtcNow.AddMinutes(MapRefreshIntervalMinutes)
            : DateTime.MinValue;
        StartPrivacyBannerMonitoring(_playWindow, "démarrage de la surveillance Watchdog");
        _watchTimer.Start();
        StartWatchButton.IsEnabled = false;
        StopWatchButton.IsEnabled = true;
        RefreshWindowsButton.IsEnabled = false;
        MapWindowComboBox.IsEnabled = false;
        PlayWindowComboBox.IsEnabled = false;

        WatchdogStatusText.Text = "Surveillance active : contrôle de la carte toutes les 2 secondes.";
        AdrenalineStatusText.Text = _adrenalineGauge.IsAvailable
            ? "Surveillance de Poussée d'adrénaline active : déclenchement préparé à 100 %."
            : "OCR Windows indisponible : la jauge d'adrénaline ne peut pas être lue.";
        WatchdogDetailText.Text = AutoRecoveryCheckBox.IsChecked == true
            ? $"En cas de blocage, seule la carte sera fermée puis relancée avec la page « Jouer » conservée. Relance préventive toutes les {MapRefreshIntervalMinutes} minutes."
            : "Détection uniquement. Aucune fermeture ni relance automatique tant que la récupération automatique est désactivée.";
        AddLog($"Surveillance active. Carte : {_mapWindow.Title} (PID {_mapWindow.ProcessId}).");
        AddLog($"Page protégée : {_playWindow.Title} (PID {_playWindow.ProcessId}).");
        AddLog(AutoRecoveryCheckBox.IsChecked == true
            ? $"Récupération automatique activée. Relance préventive de la carte dans {MapRefreshIntervalMinutes} minutes."
            : "Récupération automatique désactivée.");
    }

    private void StopWatchButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRecovering)
        {
            MessageBox.Show("Une récupération est en cours. Laisse-la terminer afin que la reconnexion ne reste pas à mi-chemin.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        StopMonitoring("Surveillance arrêtée manuellement.");
    }

    private void StopMonitoring(string reason)
    {
        _watchTimer.Stop();
        _privacyBannerTimer.Stop();
        _startupPrivacyWatchActive = false;
        _privacyBackgroundMonitoringActive = false;
        _privacyTargetWindow = null;
        _adrenalineReadInProgress = false;
        _nextMapRestartUtc = DateTime.MinValue;
        StartWatchButton.IsEnabled = true;
        StopWatchButton.IsEnabled = false;
        RefreshWindowsButton.IsEnabled = true;
        MapWindowComboBox.IsEnabled = true;
        PlayWindowComboBox.IsEnabled = true;
        WatchdogStatusText.Text = reason;
        AdrenalineStatusText.Text = "Surveillance de Poussée d'adrénaline inactive.";
        AddLog(reason);
    }

    private async void WatchTimer_Tick(object? sender, EventArgs e)
    {
        if (_isRecovering) return;

        if (_mapWindow is null)
        {
            StopMonitoring("Aucune fenêtre de carte sélectionnée.");
            return;
        }

        if (!IsSeafightWindowIdentityValid(_mapWindow))
        {
            if (AutoRecoveryCheckBox.IsChecked == true && IsOriginalMapGoneOrExited(_mapWindow))
            {
                AddLog("La carte a disparu/crashé. Récupération automatique déclenchée.");
                await RecoverMapAsync();
                return;
            }

            StopMonitoring("La fenêtre de la carte a disparu ou son identité de processus a changé. Actualise et sélectionne-la à nouveau.");
            return;
        }

        if (_playWindow is null || !IsSeafightWindowIdentityValid(_playWindow) ||
            _playWindow.Handle == _mapWindow.Handle)
        {
            StopMonitoring("La page « Jouer » a disparu ou sa session n'est plus valide. La carte n'a pas été fermée.");
            WatchdogDetailText.Text = "Reconnecte la page « Jouer », puis sélectionne à nouveau les deux fenêtres avant de relancer la surveillance.";
            AddLog("Page « Jouer » absente, expirée ou confondue avec la carte : aucune relance automatique n'a été tentée.");
            return;
        }

        if (AutoRecoveryCheckBox.IsChecked == true &&
            _nextMapRestartUtc != DateTime.MinValue &&
            DateTime.UtcNow >= _nextMapRestartUtc)
        {
            AddLog($"Relance préventive : {MapRefreshIntervalMinutes} minutes écoulées. Fermeture puis réouverture de la seule carte maritime.");
            await RecoverMapAsync(scheduledRestart: true);
            return;
        }

        // La jauge Poussée d'adrénaline fait maintenant partie directement de la boucle watchdog.
        // Une seule boucle surveille donc la carte et déclenche automatiquement l'action à 100 %.
        if (_adrenalineGauge.IsAvailable && !_adrenalineReadInProgress)
            await MonitorAdrenalineGaugeAsync(_mapWindow);

        if (WindowScanner.IsHungAppWindow(_mapWindow.Handle))
        {
            _hungReadings++;
            WatchdogStatusText.Text = $"Blocage possible : contrôle {_hungReadings}/3.";
            AddLog($"Windows signale que la carte ne répond plus ({_hungReadings}/3).");
        }
        else
        {
            if (_hungReadings > 0) AddLog("La carte répond de nouveau.");
            _hungReadings = 0;
            WatchdogStatusText.Text = "Surveillance active : la carte répond normalement.";
        }

        if (_hungReadings >= 3)
        {
            if (AutoRecoveryCheckBox.IsChecked == true)
                await RecoverMapAsync();
            else
            {
                StopMonitoring("Blocage confirmé : récupération automatique désactivée.");
                WatchdogDetailText.Text = "La fenêtre de la carte n'a pas été fermée. Active la récupération automatique pour utiliser la reconnexion.";
                AddLog("Blocage confirmé. Aucune action effectuée (récupération désactivée).");
                MessageBox.Show(
                    "Casualidad a détecté que la carte ne répond plus. La récupération automatique est désactivée.",
                    "Casualidad - Blocage détecté", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private async Task MonitorAdrenalineGaugeAsync(WindowCandidate mapWindow)
    {
        _adrenalineReadInProgress = true;

        try
        {
            int? percentage = await _adrenalineGauge.ReadPercentageAsync(mapWindow.Handle);
            if (!percentage.HasValue)
                return;

            AdrenalinePercentageText.Text = $"{percentage.Value} %";
            AdrenalineStatusText.Text = percentage.Value >= 100
                ? "Poussée d'adrénaline à 100 % : fonction prête à être déclenchée."
                : $"Poussée d'adrénaline détectée à {percentage.Value} %.";

            if (_adrenalineGauge.ConsumeReached100())
            {
                await AdrenalineReached100Async();
            }
        }
        catch
        {
            // OCR/capture failure must never interrupt the Seafight watchdog.
        }
        finally
        {
            _adrenalineReadInProgress = false;
        }
    }

    private async Task AdrenalineReached100Async()
    {
        AddLog("POUSSÉE D'ADRÉNALINE = 100 % : déclenchement automatique détecté.");

        if (_mapWindow is null)
            return;

        bool clicked = await WindowScanner.ClickWindowRelativeAsync(
            _mapWindow.Handle,
            _mapWindow.ProcessId,
            _mapWindow.ProcessStartTimeUtcTicks,
            AdrenalineGaugeService.ActivationX,
            AdrenalineGaugeService.ActivationY);

        AddLog(clicked
            ? "Bouton Poussée d'adrénaline cliqué automatiquement."
            : "Impossible de cliquer automatiquement sur Poussée d'adrénaline.");
    }

    private async Task RecoverMapAsync(bool scheduledRestart = false)
    {
        if (_isRecovering)
            return;

        WindowCandidate? mapToRestart = _mapWindow;
        WindowCandidate? protectedPage = _playWindow;

        if (mapToRestart is null || protectedPage is null ||
            mapToRestart.Handle == protectedPage.Handle)
        {
            StopMonitoring("Récupération impossible : sélectionne deux fenêtres Seafight distinctes.");
            AddLog("Récupération annulée : la carte et la page Jouer ne sont pas deux fenêtres distinctes.");
            return;
        }

        _isRecovering = true;
        _watchTimer.Stop();
        _privacyBannerTimer.Stop();
        _startupPrivacyWatchActive = false;
        _privacyBackgroundMonitoringActive = false;
        _privacyTargetWindow = null;
        StartWatchButton.IsEnabled = false;
        StopWatchButton.IsEnabled = false;
        RefreshWindowsButton.IsEnabled = false;
        MapWindowComboBox.IsEnabled = false;
        PlayWindowComboBox.IsEnabled = false;

        try
        {
            WatchdogStatusText.Text = scheduledRestart
                ? "Relance préventive : fermeture de la carte maritime…"
                : "Blocage détecté : fermeture de la carte maritime…";
            WatchdogDetailText.Text = "La page « Jouer » reste ouverte. Aucune fermeture globale de Seafight ni relance d'Anker.";
            AddLog(scheduledRestart
                ? "Début de la relance préventive de la carte maritime."
                : "Début de la récupération ciblée de la carte maritime.");

            if (!IsSeafightWindowIdentityValid(protectedPage))
                throw new InvalidOperationException("La page « Jouer » n'est plus valide ou sa session est déconnectée. Casualidad ne fermera pas cette fenêtre.");

            if (IsSeafightWindowIdentityValid(mapToRestart))
            {
                bool closed = await CloseOnlyMapWindowAsync(mapToRestart, protectedPage);
                if (!closed)
                    throw new InvalidOperationException(
                        "Casualidad n'a pas pu fermer uniquement la fenêtre de la carte sans risquer de fermer la page « Jouer ». La page protégée a été conservée.");
            }
            else if (IsOriginalMapGoneOrExited(mapToRestart))
            {
                AddLog("La fenêtre de la carte était déjà fermée ou avait crashé.");
            }
            else
            {
                throw new InvalidOperationException("L'identité de la fenêtre carte a changé. Fermeture annulée par sécurité.");
            }

            if (!IsSeafightWindowIdentityValid(protectedPage))
                throw new InvalidOperationException("La page « Jouer » s'est fermée pendant la fermeture de la carte. Aucune autre action n'a été envoyée.");

            WatchdogStatusText.Text = "Carte fermée. Activation du bouton « Jouer »…";
            AddLog("Page « Jouer » conservée. Activation du bouton avec la méthode de clic déjà configurée.");

            if (!await LaunchGameMapAsync(protectedPage))
                throw new InvalidOperationException(
                    "La page « Jouer » est toujours présente, mais le clic sur « Jouer » n'a pas pu être effectué.");

            WatchdogStatusText.Text = "Bouton « Jouer » activé. Attente de la nouvelle carte…";
            WindowCandidate? replacement = await WaitForReplacementMapWindowAsync(
                protectedPage, TimeSpan.FromSeconds(90));

            if (replacement is null)
                throw new TimeoutException(
                    "Aucune nouvelle fenêtre de carte n'a été détectée après le clic sur « Jouer ». La session de la page arrière-plan a peut-être expiré. Vérifie la page « Jouer » avant de relancer la surveillance.");

            if (!IsSeafightWindowIdentityValid(protectedPage))
                throw new InvalidOperationException("La page « Jouer » a disparu pendant le chargement de la carte.");

            _ankerLoginWindow = protectedPage;
            RefreshWindowChoicesAndSelect(replacement, protectedPage);
            _hungReadings = 0;
            _nextMapRestartUtc = AutoRecoveryCheckBox.IsChecked == true
                ? DateTime.UtcNow.AddMinutes(MapRefreshIntervalMinutes)
                : DateTime.MinValue;

            StartPrivacyBannerMonitoring(protectedPage, "après relance de la carte maritime");
            _watchTimer.Start();
            StartWatchButton.IsEnabled = false;
            StopWatchButton.IsEnabled = true;
            RefreshWindowsButton.IsEnabled = false;
            MapWindowComboBox.IsEnabled = false;
            PlayWindowComboBox.IsEnabled = false;

            WatchdogStatusText.Text = scheduledRestart
                ? "Relance préventive réussie : la carte maritime a redémarré."
                : "Récupération réussie : la carte maritime a redémarré.";
            WatchdogDetailText.Text = $"Page « Jouer » conservée (PID {protectedPage.ProcessId}). Nouvelle carte détectée (PID {_mapWindow!.ProcessId}).";
            AddLog($"Carte relancée avec succès. Page « Jouer » conservée (PID {protectedPage.ProcessId}), nouvelle carte PID {_mapWindow.ProcessId}.");
            if (_nextMapRestartUtc != DateTime.MinValue)
                AddLog($"Prochaine relance préventive dans {MapRefreshIntervalMinutes} minutes.");
        }
        catch (Exception ex)
        {
            StopMonitoring("Relance de la carte interrompue.");
            WatchdogDetailText.Text = ex.Message;
            AddLog("ERREUR de relance ciblée : " + ex.Message);
            MessageBox.Show(
                ex.Message + Environment.NewLine + Environment.NewLine +
                "Casualidad n'a pas fermé la page « Jouer » et n'a pas continué après l'échec.",
                "Casualidad - Relance de la carte", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _isRecovering = false;
        }
    }

    private void StartPrivacyBannerMonitoring(WindowCandidate? window, string reason)
    {
        if (window is null || !IsSeafightWindowIdentityValid(window))
            return;

        // Search continuously during the first 30 seconds, even if the panel
        // is initially absent. Then retain the low-rate background check while
        // the Watchdog session remains active.
        _startupPrivacyWatchUntil = DateTime.UtcNow.AddSeconds(15);
        _startupPrivacyWatchActive = true;
        _privacyBackgroundMonitoringActive = true;
        _privacyTargetWindow = window;
        _lastPrivacyCheck = DateTime.MinValue;
        _privacyBannerTimer.Start();
        AddLog("Surveillance prioritaire « J'ACCEPTE » activée pendant 15 secondes (" + reason + ").");
    }

    private async void PrivacyBannerTimer_Tick(object? sender, EventArgs e)
    {
        if (_privacyClickInProgress)
            return;

        await CheckPrivacyBannerAsync(GetPrivacyTargetWindow());

        if (_startupPrivacyWatchActive && DateTime.UtcNow >= _startupPrivacyWatchUntil)
        {
            _startupPrivacyWatchActive = false;
            AddLog("Fenêtre prioritaire de 15 secondes terminée. Surveillance discrète du bandeau maintenue.");
        }

        if (!_startupPrivacyWatchActive && !_watchTimer.IsEnabled && !_isLaunchingAnker &&
            !_isRecovering && !_privacyBackgroundMonitoringActive)
            _privacyBannerTimer.Stop();
    }


    private WindowCandidate? GetPrivacyTargetWindow()
    {
        if (_privacyTargetWindow is not null &&
            IsSeafightWindowIdentityValid(_privacyTargetWindow))
            return _privacyTargetWindow;

        if (_playWindow is not null && IsSeafightWindowIdentityValid(_playWindow))
            return _playWindow;

        if (_ankerLoginWindow is not null && IsSeafightWindowIdentityValid(_ankerLoginWindow))
            return _ankerLoginWindow;

        return null;
    }

    private void StartPrivacyBannerBackgroundMonitoring(WindowCandidate? window, string reason)
    {
        if (window is null || !IsSeafightWindowIdentityValid(window))
            return;

        _startupPrivacyWatchActive = false;
        _privacyBackgroundMonitoringActive = true;
        _privacyTargetWindow = window;
        _startupPrivacyWatchUntil = DateTime.UtcNow;
        _lastPrivacyCheck = DateTime.MinValue;
        _privacyBannerTimer.Start();
        AddLog("Surveillance discrète « J'ACCEPTE » active après connexion (" + reason + ").");
    }

    private async Task CheckPrivacyBannerAsync(WindowCandidate? window)
    {
        if (_privacyClickInProgress || window is null)
            return;

        if (!_startupPrivacyWatchActive && !_watchTimer.IsEnabled && !_isLaunchingAnker &&
            !_isRecovering && !_privacyBackgroundMonitoringActive)
            return;

        int minimumInterval = _startupPrivacyWatchActive ? 200 : 1500;
        if ((DateTime.UtcNow - _lastPrivacyCheck).TotalMilliseconds < minimumInterval)
            return;

        _lastPrivacyCheck = DateTime.UtcNow;

        if (!IsSeafightWindowIdentityValid(window))
            return;

        _privacyClickInProgress = true;
        try
        {
            if (await AnkerLoginAutomationService.TryAcceptPrivacyBannerAsync(window))
                AddLog("Bandeau de confidentialité « J'ACCEPTE » détecté et accepté automatiquement.");
        }
        catch (Exception ex)
        {
            // A transient UI Automation/pixel-read failure must not interrupt the watchdog.
            AddLog("Vérification du bandeau reportée : " + ex.Message);
        }
        finally
        {
            _privacyClickInProgress = false;
        }
    }

    private static async Task<bool> LaunchGameMapAsync(WindowCandidate window)
    {
        const int waitBeforeClickSeconds = 3;

        for (int second = 0; second < waitBeforeClickSeconds; second++)
        {
            if (!IsSeafightWindowIdentityValid(window))
                return false;

            await Task.Delay(1000);
        }

        // Le flux historique de Casualidad utilisait cette position pour le bouton
        // « Jouer ». WindowScanner gère l'activation, le focus et le clic de façon
        // sécurisée avec l'identité du processus Seafight.
        bool clicked = await WindowScanner.ClickWindowRelativeAsync(
            window.Handle,
            window.ProcessId,
            window.ProcessStartTimeUtcTicks,
            PlayButtonRelativeX,
            PlayButtonRelativeY);

        return clicked;
    }

    private static void StopAllSeafightProcesses()
    {
        foreach (Process process in Process.GetProcessesByName("Seafight"))
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(8000);
                }
            }
            catch
            {
                // A process that has already exited or cannot be terminated is ignored.
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private static bool IsOriginalMapGoneOrExited(WindowCandidate window)
    {
        try
        {
            using Process process = Process.GetProcessById(window.ProcessId);

            if (process.HasExited)
                return true;

            if (!process.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase))
                return false;

            if (window.ProcessStartTimeUtcTicks > 0 &&
                process.StartTime.ToUniversalTime().Ticks != window.ProcessStartTimeUtcTicks)
                return false;

            return !WindowScanner.IsWindow(window.Handle);
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSeafightWindowIdentityValid(WindowCandidate window)
    {
        if (!WindowScanner.IsWindow(window.Handle))
            return false;

        if (!WindowScanner.TryGetWindowProcessId(window.Handle, out int currentPid) ||
            currentPid != window.ProcessId)
            return false;

        try
        {
            using Process process = Process.GetProcessById(window.ProcessId);
            if (process.HasExited ||
                !process.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase))
                return false;

            return window.ProcessStartTimeUtcTicks > 0 &&
                   process.StartTime.ToUniversalTime().Ticks == window.ProcessStartTimeUtcTicks;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> CloseOnlyMapWindowAsync(
        WindowCandidate map, WindowCandidate protectedPage)
    {
        if (map.Handle == protectedPage.Handle ||
            !IsSeafightWindowIdentityValid(protectedPage))
            return false;

        // Un crash peut déjà avoir détruit le HWND de la carte : dans ce cas,
        // il n'y a rien à fermer et la page Jouer reste intacte.
        if (!WindowScanner.IsWindow(map.Handle))
            return true;

        if (!IsSeafightWindowIdentityValid(map) ||
            !WindowScanner.TryGetWindowProcessId(map.Handle, out int currentPid) ||
            currentPid != map.ProcessId)
            return false;

        AddLog($"Fermeture de la seule fenêtre carte (HWND {map.Handle}, PID {map.ProcessId}).");
        WindowScanner.TryPostClose(map.Handle);

        if (await WaitForWindowCloseAsync(map.Handle, protectedPage, 3500))
            return true;

        // Dernier recours : on ne termine le processus que s'il est différent
        // du processus de la page Jouer. Si les deux fenêtres partagent le même
        // processus, tuer le processus fermerait aussi la page protégée.
        if (!IsSeafightWindowIdentityValid(protectedPage) ||
            map.ProcessId == protectedPage.ProcessId)
            return false;

        try
        {
            using Process mapProcess = Process.GetProcessById(map.ProcessId);
            if (mapProcess.HasExited)
                return !WindowScanner.IsWindow(map.Handle);

            if (!mapProcess.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase) ||
                map.ProcessStartTimeUtcTicks <= 0 ||
                mapProcess.StartTime.ToUniversalTime().Ticks != map.ProcessStartTimeUtcTicks)
                return false;

            if (!IsSeafightWindowIdentityValid(protectedPage))
                return false;

            AddLog($"La fenêtre carte ne répond pas à WM_CLOSE. Arrêt forcé du processus carte PID {map.ProcessId} (PID protégé : {protectedPage.ProcessId}).");
            mapProcess.Kill();

            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (timer.Elapsed < TimeSpan.FromSeconds(8))
            {
                if (!WindowScanner.IsWindow(map.Handle))
                    return IsSeafightWindowIdentityValid(protectedPage);

                if (!IsSeafightWindowIdentityValid(protectedPage))
                    return false;

                await Task.Delay(200);
            }

            return !WindowScanner.IsWindow(map.Handle) &&
                   IsSeafightWindowIdentityValid(protectedPage);
        }
        catch (ArgumentException)
        {
            return !WindowScanner.IsWindow(map.Handle) &&
                   IsSeafightWindowIdentityValid(protectedPage);
        }
        catch (Exception ex)
        {
            AddLog("Arrêt forcé de la carte impossible : " + ex.Message);
            return false;
        }
    }

    private static async Task<bool> WaitForWindowCloseAsync(
        IntPtr mapHandle, WindowCandidate protectedPage, int timeoutMilliseconds)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();

        while (timer.ElapsedMilliseconds < timeoutMilliseconds)
        {
            if (!WindowScanner.IsWindow(mapHandle))
                return IsSeafightWindowIdentityValid(protectedPage);

            if (!IsSeafightWindowIdentityValid(protectedPage))
                return false;

            await Task.Delay(150);
        }

        return !WindowScanner.IsWindow(mapHandle) &&
               IsSeafightWindowIdentityValid(protectedPage);
    }

    private static async Task<WindowCandidate?> WaitForReplacementMapWindowAsync(
        WindowCandidate protectedPage, TimeSpan timeout)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();

        while (timer.Elapsed < timeout)
        {
            if (!IsSeafightWindowIdentityValid(protectedPage))
                return null;

            WindowCandidate? replacement = WindowScanner.FindSeafightWindows()
                .Where(w =>
                    w.Handle != protectedPage.Handle &&
                    w.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase) &&
                    w.ProcessStartTimeUtcTicks > 0 &&
                    w.Width >= 700 &&
                    w.Height >= 500)
                .Where(IsSeafightWindowIdentityValid)
                .OrderByDescending(w => (long)w.Width * w.Height)
                .FirstOrDefault();

            if (replacement is not null)
                return replacement;

            await Task.Delay(1000);
        }

        return null;
    }

    private void RefreshWindowChoicesAndSelect(
        WindowCandidate replacement, WindowCandidate protectedPage)
    {
        _loadingWindowChoices = true;
        try
        {
            var windows = WindowScanner.FindSeafightWindows();

            MapWindowComboBox.ItemsSource = null;
            PlayWindowComboBox.ItemsSource = null;
            MapWindowComboBox.ItemsSource = windows;
            PlayWindowComboBox.ItemsSource = windows;

            _mapWindow = windows.FirstOrDefault(w => w.Handle == replacement.Handle);
            _playWindow = windows.FirstOrDefault(w => w.Handle == protectedPage.Handle);

            MapWindowComboBox.SelectedItem = _mapWindow;
            PlayWindowComboBox.SelectedItem = _playWindow;

            MapWindowDetails.Text = Describe(_mapWindow);
            PlayWindowDetails.Text = Describe(_playWindow);

            if (_mapWindow is null || _playWindow is null)
                throw new InvalidOperationException("La nouvelle fenêtre carte ou la page protégée n'a pas pu être actualisée dans la liste.");
        }
        finally
        {
            _loadingWindowChoices = false;
        }
    }

    private void AddLog(string message)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss");
        WatchdogLogList.Items.Insert(0, $"[{timestamp}] {message}");
        while (WatchdogLogList.Items.Count > 100)
            WatchdogLogList.Items.RemoveAt(WatchdogLogList.Items.Count - 1);

        AppLog.Write(message);
    }
}