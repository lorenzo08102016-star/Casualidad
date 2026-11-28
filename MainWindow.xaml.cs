using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Casualidad;

public partial class MainWindow : Window
{
    private readonly UpdateService _updates = new();
    private readonly DispatcherTimer _watchTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private WindowCandidate? _mapWindow;
    private WindowCandidate? _playWindow;
    private int _hungReadings;
    private bool _checkingForUpdates;
    private bool _loadingWindowChoices;

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Version : {_updates.CurrentVersion}";
        _watchTimer.Tick += WatchTimer_Tick;
        UpdateStatusText.Text = "Prêt.";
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
        if (_loadingWindowChoices) return;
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
        if (_mapWindow.Handle == _playWindow.Handle)
        {
            MessageBox.Show("La carte et la page Jouer doivent être deux fenêtres différentes.",
                "Casualidad", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!WindowScanner.IsWindow(_mapWindow.Handle) || !WindowScanner.IsWindow(_playWindow.Handle))
        {
            MessageBox.Show("Une fenêtre a disparu. Actualise la liste avant de démarrer.",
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
        WatchdogStatusText.Text = "Surveillance active : contrôle de la carte toutes les 2 secondes.";
        WatchdogDetailText.Text = "La page Jouer est protégée. Cette version n'arrête et ne redémarre aucune fenêtre.";
        AddLog($"Surveillance active. Carte : {_mapWindow.Title} (PID {_mapWindow.ProcessId}).");
        AddLog($"Page protégée : {_playWindow.Title} (PID {_playWindow.ProcessId}).");
    }

    private void StopWatchButton_Click(object sender, RoutedEventArgs e) =>
        StopMonitoring("Surveillance arrêtée manuellement.");

    private void StopMonitoring(string reason)
    {
        _watchTimer.Stop();
        StartWatchButton.IsEnabled = true;
        StopWatchButton.IsEnabled = false;
        RefreshWindowsButton.IsEnabled = true;
        MapWindowComboBox.IsEnabled = true;
        PlayWindowComboBox.IsEnabled = true;
        WatchdogStatusText.Text = reason;
        AddLog(reason);
    }

    private void WatchTimer_Tick(object? sender, EventArgs e)
    {
        if (_mapWindow is null || !WindowScanner.IsWindow(_mapWindow.Handle))
        {
            StopMonitoring("La fenêtre de la carte a disparu. Actualise et sélectionne-la à nouveau.");
            return;
        }
        if (_playWindow is null || !WindowScanner.IsWindow(_playWindow.Handle))
        {
            StopMonitoring("La page Jouer a disparu. Elle doit rester ouverte pour la récupération.");
            return;
        }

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
            StopMonitoring("Blocage confirmé : la fenêtre de la carte ne répond plus.");
            WatchdogDetailText.Text = "Aucune fenêtre n'a été fermée. La récupération automatique sera ajoutée après validation de cette détection.";
            AddLog("Blocage confirmé après trois contrôles. Aucune action destructive exécutée.");
            MessageBox.Show(
                "Casualidad a détecté que la fenêtre de la carte ne répond plus.\n\nAucune fenêtre n'a été fermée dans cette version.",
                "Casualidad - Blocage détecté", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AddLog(string message)
    {
        WatchdogLogList.Items.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {message}");
        while (WatchdogLogList.Items.Count > 100)
            WatchdogLogList.Items.RemoveAt(WatchdogLogList.Items.Count - 1);
    }
}