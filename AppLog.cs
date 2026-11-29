using System;
using System.IO;
using System.Text;

namespace Casualidad;

public static class AppLog
{
    private static readonly object Sync = new();
    private static readonly string LogDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Casualidad", "Logs");

    public static string LogFilePath =>
        Path.Combine(LogDirectory, "Casualidad.log");

    public static void Write(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(LogDirectory);
                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}";
                File.AppendAllText(LogFilePath, line, new UTF8Encoding(false));
            }
        }
        catch
        {
            // Logging must never interrupt Casualidad.
        }
    }
}
