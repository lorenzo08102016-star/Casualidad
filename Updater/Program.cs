using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

static string? GetArgument(string[] args, string name)
{
    for (int i = 0; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            return args[i + 1];
    }
    return null;
}

string? package = GetArgument(args, "--package");
string? pidText = GetArgument(args, "--pid");
string? target = GetArgument(args, "--target");
string? expectedHash = GetArgument(args, "--sha256");

if (string.IsNullOrWhiteSpace(package) ||
    string.IsNullOrWhiteSpace(target) ||
    string.IsNullOrWhiteSpace(expectedHash) ||
    !int.TryParse(pidText, out int processId))
    return;

try
{
    // Wait for Casualidad to close before replacing its files.
    try
    {
        using Process app = Process.GetProcessById(processId);
        if (!app.WaitForExit(30000))
            throw new TimeoutException("Casualidad ne s'est pas fermée dans le délai prévu.");
    }
    catch (ArgumentException)
    {
        // The app already exited.
    }

    if (!File.Exists(package))
        throw new FileNotFoundException("Archive de mise à jour introuvable.", package);

    using (FileStream archiveStream = File.OpenRead(package))
    {
        string actualHash = Convert.ToHexString(SHA256.HashData(archiveStream)).ToLowerInvariant();
        string wantedHash = expectedHash.Trim().ToLowerInvariant();

        if (!CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actualHash),
            Encoding.ASCII.GetBytes(wantedHash)))
            throw new InvalidDataException("Le SHA-256 de l'archive ne correspond pas.");
    }

    string staging = Path.Combine(Path.GetTempPath(),
        "Casualidad_Staging_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(staging);

    ZipFile.ExtractToDirectory(package, staging);

    foreach (string file in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
    {
        string relative = Path.GetRelativePath(staging, file);
        string normalizedTarget = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string destination = Path.GetFullPath(Path.Combine(normalizedTarget, relative));
        string targetRoot = normalizedTarget + Path.DirectorySeparatorChar;

        if (!destination.StartsWith(targetRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Chemin de fichier invalide dans l'archive.");

        string? parent = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        File.Copy(file, destination, true);
    }

    Directory.Delete(staging, true);
    if (File.Exists(package))
        File.Delete(package);

    string appPath = Path.Combine(Path.GetFullPath(target), "Casualidad.exe");
    if (!File.Exists(appPath))
        throw new FileNotFoundException("Casualidad.exe est absent après la mise à jour.", appPath);

    Process.Start(new ProcessStartInfo
    {
        FileName = appPath,
        WorkingDirectory = target,
        UseShellExecute = true
    });
}
catch (Exception ex)
{
    try
    {
        string logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Casualidad",
            "updater-error.log");

        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        File.AppendAllText(logPath,
            $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}{Environment.NewLine}");
    }
    catch { }

    // Try to restore access to the installed app if an error occurred.
    try
    {
        string appPath = Path.Combine(target, "Casualidad.exe");
        if (File.Exists(appPath))
            Process.Start(new ProcessStartInfo
            {
                FileName = appPath,
                WorkingDirectory = target,
                UseShellExecute = true
            });
    }
    catch { }
}