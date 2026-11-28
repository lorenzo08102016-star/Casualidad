using System;
using System.Windows;

namespace Casualidad;

public partial class MainWindow : Window
{
    private readonly UpdateService _updates = new();

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Version actuelle : {_updates.CurrentVersion}";
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        StatusText.Text = "Vérification des mises à jour GitHub…";

        try
        {
            var update = await _updates.CheckAsync();

            if (!update.UpdateAvailable)
            {
                StatusText.Text = $"Tu utilises la dernière version ({_updates.CurrentVersion}).";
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
            StatusText.Text = "Impossible de vérifier ou d'installer la mise à jour.";
            MessageBox.Show(ex.Message, "Casualidad - Mise à jour",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            UpdateButton.IsEnabled = true;
        }
    }
}