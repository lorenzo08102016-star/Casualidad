using System;
using System.Diagnostics;
using System.IO;

namespace Casualidad;

public static class AnkerLauncherService
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Casualidad");

    private static readonly string SettingsPath = Path.Combine(
        SettingsDirectory, "anker-launcher-path.txt");

    public static string? LoadSavedPath()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return null;

            string path = File.ReadAllText(SettingsPath).Trim();
            return IsValidLauncherPath(path) ? path : null;
        }
        catch
        {
            return null;
        }
    }

    public static bool IsValidLauncherPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        string extension = Path.GetExtension(path);
        if (!extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            return false;

        return File.Exists(path);
    }

    public static void SavePath(string path)
    {
        if (!IsValidLauncherPath(path))
            throw new FileNotFoundException("Le fichier Anker sélectionné est introuvable ou n'est pas un .exe/.lnk valide.", path);

        Directory.CreateDirectory(SettingsDirectory);
        File.WriteAllText(SettingsPath, path);
    }

    public static void Launch(string path)
    {
        if (!IsValidLauncherPath(path))
            throw new FileNotFoundException("Anker n'est plus à l'emplacement enregistré. Sélectionne à nouveau son fichier.", path);

        var startInfo = new ProcessStartInfo
        {
            FileName = path,
            WorkingDirectory = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
            UseShellExecute = true
        };

        Process? process = Process.Start(startInfo);
        if (process is null)
            throw new InvalidOperationException("Windows n'a pas confirmé le démarrage d'Anker.");
    }
}
