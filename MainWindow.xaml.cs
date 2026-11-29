using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Casualidad;

public partial class MainWindow : Window
{
    private const double PlayButtonRelativeX = 0.64;
    private const double PlayButtonRelativeY = 0.105;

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
    private WindowCandidate? _ankerLoginWindow;

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Version : {_updates.CurrentVersion}";
        _watchTimer.Tick += WatchTimer_Tick;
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

            await AnkerLoginAutomationService.UnlockAndConnectAsync(
                _ankerLoginWindow, masterPassword, accountName, acceptCookies, clickConnect);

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
        if (_mapWindow is null || _playWindow is null)
        {
            MessageBox.Show("Sélectionne d'abord la fenêtre de la carte et la page avec le bouton Jouer.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_mapWindow.Handle == _playWindow.Handle || _mapWindow.ProcessId == _playWindow.ProcessId)
        {
            MessageBox.Show("La carte et la page Jouer doivent être deux fenêtres et deux processus différents.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!IsSeafightWindowIdentityValid(_mapWindow) || !IsSeafightWindowIdentityValid(_playWindow))
        {
            MessageBox.Show("Une fenêtre a changé ou ne correspond plus au processus Seafight attendu. Actualise la liste.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Warning);
            RefreshWindows();
            return;
        }

        _hungReadings = 0;
        _watchTimer.Start();
        StartWatchButton.IsEnabled = false;
        StopWatchButton.IsEnabled = true;
        RefreshWindowsButton.IsEnabled = false;
        MapWindowComboBox.IsEnabled = false;
        PlayWindowComboBox.IsEnabled = false;

        WatchdogStatusText.Text = "Surveillance active : contrôle de la carte toutes les 2 secondes. Jauge adrénaline : actualisation chaque seconde.";
        AdrenalineStatusText.Text = _adrenalineGauge.IsAvailable
            ? "Surveillance de Poussée d'adrénaline active : déclenchement préparé à 100 %."
            : "OCR Windows indisponible : la jauge d'adrénaline ne peut pas être lue.";
        WatchdogDetailText.Text = AutoRecoveryCheckBox.IsChecked == true
            ? "Après trois contrôles bloqués, Casualidad fermera uniquement le processus de la carte, cliquera sur Jouer dans la page protégée et attendra le retour du jeu."
            : "Détection uniquement. Aucune fenêtre ne sera fermée tant que la récupération automatique est désactivée.";
        AddLog($"Surveillance active. Carte : {_mapWindow.Title} (PID {_mapWindow.ProcessId}).");
        AddLog($"Page protégée : {_playWindow.Title} (PID {_playWindow.ProcessId}).");
        AddLog(AutoRecoveryCheckBox.IsChecked == true
            ? "Récupération automatique activée."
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
        _adrenalineReadInProgress = false;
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

        if (_playWindow is null || !IsSeafightWindowIdentityValid(_playWindow))
        {
            StopMonitoring("La page Jouer n'est plus disponible. Elle n'a pas été touchée.");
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
            0.70,
            0.86);

        AddLog(clicked
            ? "Bouton Poussée d'adrénaline cliqué automatiquement."
            : "Impossible de cliquer automatiquement sur Poussée d'adrénaline.");
    }

    private async Task RecoverMapAsync()
    {
        if (_isRecovering || _mapWindow is null || _playWindow is null)
            return;

        _isRecovering = true;
        _watchTimer.Stop();
        StartWatchButton.IsEnabled = false;
        StopWatchButton.IsEnabled = false;
        RefreshWindowsButton.IsEnabled = false;
        MapWindowComboBox.IsEnabled = false;
        PlayWindowComboBox.IsEnabled = false;

        WindowCandidate oldMap = _mapWindow;
        WindowCandidate protectedPage = _playWindow;

        try
        {
            WatchdogStatusText.Text = "Blocage confirmé. Vérification des deux processus…";
            WatchdogDetailText.Text = "Casualidad vérifie une dernière fois les identifiants avant de fermer uniquement la carte.";
            AddLog("Début de la récupération automatique.");

            if (oldMap.ProcessId == protectedPage.ProcessId ||
                oldMap.Handle == protectedPage.Handle)
                throw new InvalidOperationException("La carte et la page Jouer ne sont pas deux processus distincts. Aucun processus n'a été fermé.");

            bool mapStillValid = IsSeafightWindowIdentityValid(oldMap);
            if (!mapStillValid && !IsOriginalMapGoneOrExited(oldMap))
                throw new InvalidOperationException("L'identité de la fenêtre carte a changé. Aucun processus n'a été fermé.");

            if (!IsSeafightWindowIdentityValid(protectedPage))
                throw new InvalidOperationException("La page Jouer n'est plus valide. Aucun processus n'a été fermé.");

            WatchdogStatusText.Text = mapStillValid
                ? "Fermeture du processus de la carte bloquée…"
                : "La carte est déjà fermée/crashée. Reconnexion en cours…";
            AddLog(mapStillValid
                ? $"Fermeture ciblée de la carte PID {oldMap.ProcessId}. La page PID {protectedPage.ProcessId} est protégée."
                : $"Carte PID {oldMap.ProcessId} déjà disparue. La page PID {protectedPage.ProcessId} reste protégée.");

            bool mapStopped = await StopOnlyMapProcessAsync(oldMap, protectedPage);
            if (!mapStopped)
                throw new InvalidOperationException("La fenêtre carte n'a pas pu être fermée proprement. La reconnexion n'a pas été lancée.");

            if (!IsSeafightWindowIdentityValid(protectedPage))
                throw new InvalidOperationException("La page Jouer a disparu après la fermeture de la carte. Aucun clic n'a été envoyé.");

            await Task.Delay(1200);

            WatchdogStatusText.Text = "Carte fermée. Clic sur le bouton Jouer…";
            WatchdogDetailText.Text = "Le pointeur sera remis à sa position précédente après le clic.";
            AddLog($"Clic de reconnexion sur la page protégée PID {protectedPage.ProcessId}.");

            bool clicked = await WindowScanner.ClickWindowRelativeAsync(
                protectedPage.Handle,
                protectedPage.ProcessId,
                protectedPage.ProcessStartTimeUtcTicks,
                PlayButtonRelativeX,
                PlayButtonRelativeY);

            if (!clicked)
                throw new InvalidOperationException("Windows n'a pas laissé Casualidad activer la page Jouer, ou la position du bouton n'a pas pu être confirmée. Aucun autre clic n'a été tenté.");

            WatchdogStatusText.Text = "Bouton Jouer cliqué. Attente du retour de la carte…";
            AddLog("Bouton Jouer cliqué. Recherche de la nouvelle fenêtre carte.");

            WindowCandidate? replacement = null;
            int minimumWidth = Math.Max(700, protectedPage.Width + 100);

            for (int second = 0; second < 60; second++)
            {
                if (!IsSeafightWindowIdentityValid(protectedPage))
                    throw new InvalidOperationException("La page Jouer protégée a disparu pendant la reconnexion.");

                replacement = WindowScanner.FindReplacementMapWindow(
                    protectedPage.ProcessId,
                    oldMap.ProcessId,
                    oldMap.ProcessStartTimeUtcTicks,
                    oldMap.Handle,
                    minimumWidth);

                if (replacement is not null)
                    break;

                if (second > 0 && second % 10 == 0)
                {
                    WatchdogStatusText.Text = $"Reconnexion en cours… {second}/60 secondes.";
                    AddLog($"Toujours en attente de la nouvelle fenêtre carte ({second}s).");
                }

                await Task.Delay(1000);
            }

            if (replacement is null)
                throw new TimeoutException("Le bouton Jouer a été cliqué, mais la nouvelle fenêtre carte n'a pas été détectée après 60 secondes. La page Jouer est restée protégée.");

            RefreshWindowChoicesAndSelect(replacement, protectedPage);

            // Restore the exact initial position AND size captured before recovery.
            // This keeps the map on the left and the protected Jouer page on the right,
            // exactly as they were before the crash.
            // Seafight peut remettre la carte en plein écran juste après son
            // lancement. On attend donc sa fin d'initialisation et on réapplique
            // la disposition originale plusieurs fois si nécessaire.
            bool mapPositionRestored = await WindowScanner.RestoreWindowPositionAfterStartupAsync(
                replacement.Handle,
                replacement.ProcessId,
                replacement.ProcessStartTimeUtcTicks,
                oldMap.X,
                oldMap.Y,
                oldMap.Width,
                oldMap.Height,
                oldMap.InitialShowCommand);

            bool playPositionRestored = WindowScanner.TryRestoreWindowPosition(
                protectedPage.Handle,
                protectedPage.ProcessId,
                protectedPage.ProcessStartTimeUtcTicks,
                protectedPage.X,
                protectedPage.Y,
                protectedPage.Width,
                protectedPage.Height,
                protectedPage.InitialShowCommand);

            if (!mapPositionRestored || !playPositionRestored)
                throw new InvalidOperationException(
                    "La reconnexion a réussi, mais Casualidad n'a pas pu restaurer la position initiale d'une des deux fenêtres.");

            AddLog($"Positions restaurées : carte {oldMap.X},{oldMap.Y} ; page Jouer {protectedPage.X},{protectedPage.Y}.");

            _hungReadings = 0;
            _watchTimer.Start();
            _adrenalineTimer.Start();
            StartWatchButton.IsEnabled = false;
            StopWatchButton.IsEnabled = true;
            RefreshWindowsButton.IsEnabled = false;
            MapWindowComboBox.IsEnabled = false;
            PlayWindowComboBox.IsEnabled = false;

            WatchdogStatusText.Text = "Récupération réussie : nouvelle carte détectée et surveillance relancée.";
            WatchdogDetailText.Text = $"Nouvelle carte : PID {replacement.ProcessId}. Page Jouer toujours protégée : PID {protectedPage.ProcessId}.";
            AddLog($"Récupération réussie. Nouvelle carte PID {replacement.ProcessId}.");
        }
        catch (Exception ex)
        {
            StopMonitoring("Récupération automatique interrompue.");
            WatchdogDetailText.Text = ex.Message;
            AddLog("ERREUR de récupération : " + ex.Message);
            MessageBox.Show(
                ex.Message + "\n\nLa page Jouer n'a pas été volontairement terminée par Casualidad.",
                "Casualidad - Récupération interrompue", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _isRecovering = false;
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

    private static async Task<bool> StopOnlyMapProcessAsync(
        WindowCandidate map, WindowCandidate protectedPage)
    {
        if (map.ProcessId == protectedPage.ProcessId)
            return false;

        if (!IsSeafightWindowIdentityValid(protectedPage))
            return false;

        try
        {
            using Process mapProcess = Process.GetProcessById(map.ProcessId);
            if (mapProcess.HasExited)
                return true;

            if (!mapProcess.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase))
                return false;

            if (map.ProcessStartTimeUtcTicks > 0 &&
                mapProcess.StartTime.ToUniversalTime().Ticks != map.ProcessStartTimeUtcTicks)
                return false;

            if (WindowScanner.IsWindow(map.Handle) &&
                WindowScanner.TryGetWindowProcessId(map.Handle, out int windowPid) &&
                windowPid == map.ProcessId)
            {
                WindowScanner.TryPostClose(map.Handle);
            }

            if (await WaitForProcessExitAsync(map.ProcessId, 2500))
                return true;

            // Last resort: terminate this exact Seafight PID only.
            // The protected Play page has already been verified to use a different PID.
            if (!IsSeafightWindowIdentityValid(protectedPage))
                return false;

            using Process stillSameMap = Process.GetProcessById(map.ProcessId);
            if (stillSameMap.HasExited)
                return true;

            if (!stillSameMap.ProcessName.Equals("Seafight", StringComparison.OrdinalIgnoreCase))
                return false;

            if (map.ProcessStartTimeUtcTicks > 0 &&
                stillSameMap.StartTime.ToUniversalTime().Ticks != map.ProcessStartTimeUtcTicks)
                return false;

            if (map.ProcessId == protectedPage.ProcessId)
                return false;

            stillSameMap.Kill();
            return await WaitForProcessExitAsync(map.ProcessId, 8000);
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

    private static async Task<bool> WaitForProcessExitAsync(int processId, int timeoutMilliseconds)
    {
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < timeoutMilliseconds)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                if (process.HasExited)
                    return true;
            }
            catch (ArgumentException)
            {
                return true;
            }

            await Task.Delay(200);
        }

        try
        {
            using Process process = Process.GetProcessById(processId);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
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
        WatchdogLogList.Items.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {message}");
        while (WatchdogLogList.Items.Count > 100)
            WatchdogLogList.Items.RemoveAt(WatchdogLogList.Items.Count - 1);
    }
}