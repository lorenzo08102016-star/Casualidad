using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Casualidad;

/// <summary>
/// Stores the Anker master password encrypted for the current Windows user.
/// The file contains only DPAPI-protected bytes, never plaintext credentials.
/// </summary>
public static class AnkerCredentialService
{
    private const int CryptProtectUiForbidden = 0x1;

    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Casualidad");

    private static readonly string SettingsPath = Path.Combine(
        SettingsDirectory, "anker-master-password.dpapi");

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob input,
        string description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob input,
        out IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        out DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static bool HasSavedMasterPassword
    {
        get
        {
            try { return File.Exists(SettingsPath) && new FileInfo(SettingsPath).Length > 0; }
            catch { return false; }
        }
    }

    public static void SaveMasterPassword(string password)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("Saisis le mot de passe principal Anker.", nameof(password));

        byte[] clearBytes = Encoding.UTF8.GetBytes(password);
        byte[]? protectedBytes = null;
        string temporaryPath = SettingsPath + ".tmp";

        try
        {
            protectedBytes = Protect(clearBytes);
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(temporaryPath, Convert.ToBase64String(protectedBytes), Encoding.ASCII);
            File.Move(temporaryPath, SettingsPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clearBytes);
            if (protectedBytes is not null)
                CryptographicOperations.ZeroMemory(protectedBytes);

            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
        }
    }

    public static char[]? LoadMasterPassword()
    {
        if (!HasSavedMasterPassword)
            return null;

        byte[]? protectedBytes = null;
        byte[]? clearBytes = null;

        try
        {
            string encoded = File.ReadAllText(SettingsPath, Encoding.ASCII).Trim();
            protectedBytes = Convert.FromBase64String(encoded);
            clearBytes = Unprotect(protectedBytes);
            return Encoding.UTF8.GetChars(clearBytes);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (protectedBytes is not null)
                CryptographicOperations.ZeroMemory(protectedBytes);
            if (clearBytes is not null)
                CryptographicOperations.ZeroMemory(clearBytes);
        }
    }

    public static void DeleteMasterPassword()
    {
        if (File.Exists(SettingsPath))
            File.Delete(SettingsPath);
    }

    private static byte[] Protect(byte[] clearBytes)
    {
        DataBlob input = AllocateBlob(clearBytes);
        DataBlob output = default;

        try
        {
            if (!CryptProtectData(
                    ref input, "Casualidad - Anker master password",
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    CryptProtectUiForbidden, out output))
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Windows n'a pas pu chiffrer le mot de passe principal Anker.");

            byte[] result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            FreeHGlobalBlob(ref input);
            FreeLocalBlob(ref output);
        }
    }

    private static byte[] Unprotect(byte[] protectedBytes)
    {
        DataBlob input = AllocateBlob(protectedBytes);
        DataBlob output = default;
        IntPtr description = IntPtr.Zero;

        try
        {
            if (!CryptUnprotectData(
                    ref input, out description,
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    CryptProtectUiForbidden, out output))
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    "Windows n'a pas pu déchiffrer le mot de passe enregistré. Il a peut-être été enregistré avec un autre compte Windows.");

            byte[] result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            FreeHGlobalBlob(ref input);
            FreeLocalBlob(ref output);
            if (description != IntPtr.Zero)
                LocalFree(description);
        }
    }

    private static DataBlob AllocateBlob(byte[] data)
    {
        IntPtr memory = Marshal.AllocHGlobal(data.Length);
        Marshal.Copy(data, 0, memory, data.Length);
        return new DataBlob { Size = data.Length, Data = memory };
    }

    private static void FreeHGlobalBlob(ref DataBlob blob)
    {
        if (blob.Data != IntPtr.Zero)
        {
            for (int i = 0; i < blob.Size; i++)
                Marshal.WriteByte(blob.Data, i, 0);
            Marshal.FreeHGlobal(blob.Data);
            blob.Data = IntPtr.Zero;
            blob.Size = 0;
        }
    }

    private static void FreeLocalBlob(ref DataBlob blob)
    {
        if (blob.Data != IntPtr.Zero)
        {
            for (int i = 0; i < blob.Size; i++)
                Marshal.WriteByte(blob.Data, i, 0);
            LocalFree(blob.Data);
            blob.Data = IntPtr.Zero;
            blob.Size = 0;
        }
    }
}
