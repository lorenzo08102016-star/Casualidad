using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Casualidad;

public sealed class UpdateService
{
    private const string LatestReleaseApi =
        "https://api.github.com/repos/lorenzo08102016-star/Casualidad/releases/latest";

    private const string PackageAssetName = "Casualidad-win-x64.zip";
    private const string HashAssetName = "Casualidad-win-x64.zip.sha256";

    private static readonly HttpClient Http = CreateHttpClient();

    public Version CurrentVersion
    {
        get
        {
            string version = typeof(UpdateService).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion ?? "0.6.1";

            version = version.Split('+')[0];
            return Version.Parse(version);
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Casualidad-Windows-App/0.6.1");
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateResult> CheckAsync()
    {
        using var response = await Http.GetAsync(LatestReleaseApi);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                response.StatusCode == System.Net.HttpStatusCode.NotFound
                    ? "Aucune version officielle n'a encore été publiée sur GitHub."
                    : $"GitHub a répondu avec le code {(int)response.StatusCode}.");
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        string tag = root.GetProperty("tag_name").GetString()
            ?? throw new InvalidDataException("La version publiée ne contient pas de tag.");

        string versionText = tag.TrimStart('v', 'V');
        var latestVersion = Version.Parse(versionText);

        if (latestVersion <= CurrentVersion)
            return UpdateResult.None(CurrentVersion);

        string? packageUrl = null;
        string? hashUrl = null;

        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "";
            string url = asset.GetProperty("browser_download_url").GetString() ?? "";

            if (name.Equals(PackageAssetName, StringComparison.OrdinalIgnoreCase))
                packageUrl = url;
            else if (name.Equals(HashAssetName, StringComparison.OrdinalIgnoreCase))
                hashUrl = url;
        }

        if (string.IsNullOrWhiteSpace(packageUrl) || string.IsNullOrWhiteSpace(hashUrl))
            throw new InvalidDataException(
                "La release GitHub ne contient pas l'archive et son fichier SHA-256.");

        return new UpdateResult(true, latestVersion, packageUrl, hashUrl);
    }

    public async Task InstallAsync(UpdateResult update)
    {
        if (!update.UpdateAvailable ||
            string.IsNullOrWhiteSpace(update.PackageUrl) ||
            string.IsNullOrWhiteSpace(update.HashUrl))
            return;

        string tempRoot = Path.Combine(Path.GetTempPath(),
            "CasualidadUpdate_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        string packagePath = Path.Combine(tempRoot, PackageAssetName);
        string hashPath = Path.Combine(tempRoot, HashAssetName);

        using (var packageResponse = await Http.GetAsync(update.PackageUrl))
        {
            packageResponse.EnsureSuccessStatusCode();
            await using var source = await packageResponse.Content.ReadAsStreamAsync();
            await using var destination = File.Create(packagePath);
            await source.CopyToAsync(destination);
        }

        using (var hashResponse = await Http.GetAsync(update.HashUrl))
        {
            hashResponse.EnsureSuccessStatusCode();
            await File.WriteAllTextAsync(hashPath,
                await hashResponse.Content.ReadAsStringAsync(), Encoding.UTF8);
        }

        string expectedHash = (await File.ReadAllTextAsync(hashPath, Encoding.UTF8))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0]
            .Trim()
            .ToLowerInvariant();

        await using (var packageStream = File.OpenRead(packagePath))
        {
            byte[] actualBytes = await SHA256.HashDataAsync(packageStream);
            string actualHash = Convert.ToHexString(actualBytes).ToLowerInvariant();

            if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(expectedHash),
                Encoding.ASCII.GetBytes(actualHash)))
                throw new InvalidDataException(
                    "La vérification SHA-256 a échoué. La mise à jour n'a pas été installée.");
        }

        string updaterSource = Path.Combine(AppContext.BaseDirectory,
            "Casualidad.Updater.exe");

        if (!File.Exists(updaterSource))
            throw new FileNotFoundException("Casualidad.Updater.exe est introuvable.", updaterSource);

        // L'updater est copié dans le dossier temporaire pour pouvoir remplacer
        // sa propre ancienne version dans le dossier d'installation.
        string updaterTemp = Path.Combine(tempRoot, "Casualidad.Updater.exe");
        File.Copy(updaterSource, updaterTemp, true);

        var start = new ProcessStartInfo
        {
            FileName = updaterTemp,
            WorkingDirectory = tempRoot,
            UseShellExecute = true
        };

        start.ArgumentList.Add("--package");
        start.ArgumentList.Add(packagePath);
        start.ArgumentList.Add("--pid");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        start.ArgumentList.Add("--target");
        start.ArgumentList.Add(AppContext.BaseDirectory);
        start.ArgumentList.Add("--sha256");
        start.ArgumentList.Add(expectedHash);

        Process.Start(start);
        ApplicationShutdown();
    }

    private static void ApplicationShutdown()
    {
        System.Windows.Application.Current.Shutdown();
    }
}

public sealed record UpdateResult(
    bool UpdateAvailable,
    Version Version,
    string? PackageUrl,
    string? HashUrl)
{
    public static UpdateResult None(Version currentVersion) =>
        new(false, currentVersion, null, null);
}