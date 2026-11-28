using System;
using System.Threading.Tasks;
using System.Windows;

namespace Casualidad;

public partial class MainWindow : Window
{
    private readonly UpdateService _updates = new();
    private bool _checkingForUpdates;

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Version actuelle : {_updates.CurrentVersion}";
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Vérification discrète au démarrage : une fenêtre de confirmation
        // apparaît uniquement lorsqu'une nouvelle version est disponible.
        await CheckForUpdatesAsync(showUpToDateMessage: false);
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync(showUpToDateMessage: true);
    }

    private async Task CheckForUpdatesAsync(bool showUpToDateMessage)
    {
        if (_checkingForUpdates)
            return;

        _checkingForUpdates = true;
        UpdateButton.IsEnabled = false;
        StatusText.Text = "Vérification des mises à jour GitHub…";

        try
        {
            var update = await _updates.CheckAsync();

            if (!update.UpdateAvailable)
            {
                StatusText.Text = $"Tu utilises la dernière version ({_updates.CurrentVersion}).";
                if (showUpToDateMessage)
                    MessageBox.Show(StatusText.Text, "Casualidad",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var answer = MessageBox.Show(
                $"Casualidad {update.Version} est disponible.\n\nInstaller cette mise à jour maintenant ?",
                "Mise à jour Casualidad",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes)
            {
                StatusText.Text = "Téléchargement et vérification du fichier…";
                await _updates.InstallAsync(update);
            }
            else
            {
                StatusText.Text = "Mise à jour reportée.";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = "Vérification des mises à jour indisponible.";
            if (showUpToDateMessage)
                MessageBox.Show(ex.Message, "Casualidad - Mise à jour",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _checkingForUpdates = false;
            UpdateButton.IsEnabled = true;
        }
    }
}