using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Relay.Core.Security;

/// <summary>
/// Stores API keys securely in Windows Credential Manager (CredWriteW/CredReadW),
/// with automatic Windows DPAPI (CurrentUser) encrypted vault fallback if Credential Manager is unavailable.
/// Never stores plaintext secrets on disk.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsCredentialSecretStore : ISecretStore
{
    private readonly string _dpapiVaultPath;
    private readonly object _gate = new();
    private bool _useDpapiFallback;

    public string StorageBackendName => _useDpapiFallback
        ? "Windows DPAPI (CurrentUser)"
        : "Windows Credential Manager";

    public WindowsCredentialSecretStore(string? dpapiDirectory = null)
    {
        var dir = dpapiDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Relay");
        Directory.CreateDirectory(dir);
        _dpapiVaultPath = Path.Combine(dir, "credentials.dpapi");
    }

    public void SetSecret(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Secret key cannot be empty.", nameof(key));

        if (string.IsNullOrWhiteSpace(value))
        {
            DeleteSecret(key);
            return;
        }

        lock (_gate)
        {
            if (!_useDpapiFallback && TryWriteCredentialManager(key, value))
                return;

            _useDpapiFallback = true;
            WriteDpapiSecret(key, value);
        }
    }

    public string? GetSecret(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        lock (_gate)
        {
            if (!_useDpapiFallback && TryReadCredentialManager(key, out var credValue))
                return credValue;

            return ReadDpapiSecret(key);
        }
    }

    public void DeleteSecret(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        lock (_gate)
        {
            TryDeleteCredentialManager(key);
            DeleteDpapiSecret(key);
        }
    }

    public bool HasSecret(string key) => !string.IsNullOrWhiteSpace(GetSecret(key));

    // --- Windows Credential Manager P/Invoke ---

    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite([In] ref NativeCredential userCredential, [In] uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredFree")]
    private static extern void CredFree([In] IntPtr cred);

    private static bool TryWriteCredentialManager(string key, string secret)
    {
        var bytes = Encoding.Unicode.GetBytes(secret);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var cred = new NativeCredential
            {
                Type = CredTypeGeneric,
                TargetName = key,
                Comment = "Relay Desktop Translator API Key",
                CredentialBlobSize = (uint)bytes.Length,
                CredentialBlob = blob,
                Persist = CredPersistLocalMachine,
                UserName = Environment.UserName
            };
            return CredWrite(ref cred, 0);
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(blob);
        }
    }

    private static bool TryReadCredentialManager(string key, out string? secret)
    {
        secret = null;
        if (!CredRead(key, CredTypeGeneric, 0, out var credPtr))
            return false;

        try
        {
            var cred = Marshal.PtrToStructure<NativeCredential>(credPtr);
            if (cred.CredentialBlob != IntPtr.Zero && cred.CredentialBlobSize > 0)
            {
                var bytes = new byte[cred.CredentialBlobSize];
                Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
                secret = Encoding.Unicode.GetString(bytes);
                return true;
            }
            return false;
        }
        finally
        {
            CredFree(credPtr);
        }
    }

    private static void TryDeleteCredentialManager(string key)
    {
        try
        {
            CredDelete(key, CredTypeGeneric, 0);
        }
        catch
        {
            // Ignore when entry does not exist
        }
    }

    // --- DPAPI CurrentUser encrypted fallback ---

    private Dictionary<string, string> LoadDpapiMap()
    {
        if (!File.Exists(_dpapiVaultPath))
            return new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            var encrypted = File.ReadAllBytes(_dpapiVaultPath);
            var plaintext = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            var json = Encoding.UTF8.GetString(plaintext);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                   ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private void SaveDpapiMap(Dictionary<string, string> map)
    {
        var json = JsonSerializer.Serialize(map);
        var plaintext = Encoding.UTF8.GetBytes(json);
        var encrypted = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
        var tempPath = _dpapiVaultPath + ".tmp";
        File.WriteAllBytes(tempPath, encrypted);
        File.Move(tempPath, _dpapiVaultPath, overwrite: true);
    }

    private void WriteDpapiSecret(string key, string value)
    {
        var map = LoadDpapiMap();
        map[key] = value;
        SaveDpapiMap(map);
    }

    private string? ReadDpapiSecret(string key)
    {
        var map = LoadDpapiMap();
        return map.TryGetValue(key, out var val) ? val : null;
    }

    private void DeleteDpapiSecret(string key)
    {
        var map = LoadDpapiMap();
        if (map.Remove(key))
            SaveDpapiMap(map);
    }
}
