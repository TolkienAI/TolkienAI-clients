using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Current-user Windows DPAPI encrypted storage for Password Vault login entries (§2) when the
/// paired service does not yet expose /api/v1/settings/logins.
/// Security boundaries:
///   - Encrypted with CryptProtectData (CRYPTPROTECT_UI_FORBIDDEN, current-user scope).
///   - Plaintext UTF-8 buffers are zeroed via Array.Clear in finally blocks.
///   - ListEntries() never returns plaintext passwords (only masked metadata).
///   - When LocalPrefs.InMemoryOnly is true (headless self-tests), never touches the owner's disk
///     and still encrypts the in-memory payload with DPAPI.
/// </summary>
public static class DpapiLoginStore
{
    private const uint CryptProtectUiForbidden = 0x1;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TolkienAI.PasswordVault.v1");
    private static readonly object Gate = new();
    private static byte[]? _inMemoryCiphertext;

    private static string StorePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TolkienAI", "vault-logins.dat");

    public static List<VaultLoginEntry> ListEntries()
    {
        lock (Gate)
        {
            return LoadRecordsLocked().Select(r => new VaultLoginEntry
            {
                Id = r.Id,
                Site = r.Site,
                Username = r.Username,
                MaskedPassword = "••••••••",
                Notes = r.Notes,
                UpdatedAt = r.UpdatedAt,
                Source = "local_dpapi",
            }).ToList();
        }
    }

    public static VaultLoginEntry Save(string site, string username, string password, string? notes = null, string? id = null)
    {
        lock (Gate)
        {
            var records = LoadRecordsLocked();
            var now = DateTimeOffset.UtcNow.ToString("O");
            var cleanSite = site.Trim();
            var cleanUser = username.Trim();
            var cleanNotes = (notes ?? "").Trim();

            StoredLoginRecord? existing = !string.IsNullOrWhiteSpace(id)
                ? records.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase))
                : records.FirstOrDefault(r =>
                    string.Equals(r.Site, cleanSite, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(r.Username, cleanUser, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                existing.Site = cleanSite;
                existing.Username = cleanUser;
                if (!string.IsNullOrEmpty(password)) existing.Password = password;
                existing.Notes = cleanNotes;
                existing.UpdatedAt = now;
            }
            else
            {
                existing = new StoredLoginRecord
                {
                    Id = "login-" + Guid.NewGuid().ToString("N")[..10],
                    Site = cleanSite,
                    Username = cleanUser,
                    Password = password,
                    Notes = cleanNotes,
                    UpdatedAt = now,
                };
                records.Insert(0, existing);
            }

            SaveRecordsLocked(records);
            var entry = new VaultLoginEntry
            {
                Id = existing.Id,
                Site = existing.Site,
                Username = existing.Username,
                MaskedPassword = "••••••••",
                Notes = existing.Notes,
                UpdatedAt = existing.UpdatedAt,
                Source = "local_dpapi",
            };
            foreach (var r in records) r.Password = "";
            return entry;
        }
    }

    public static bool Delete(string id)
    {
        lock (Gate)
        {
            var records = LoadRecordsLocked();
            var removed = records.RemoveAll(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed) SaveRecordsLocked(records);
            foreach (var r in records) r.Password = "";
            return removed;
        }
    }

    /// <summary>Used only by SelfTest to verify real Win32 DPAPI round-trip encryption &amp; zeroing.</summary>
    internal static bool SelfTestRoundTrip()
    {
        var savedMode = LocalPrefs.InMemoryOnly;
        var prevMem = _inMemoryCiphertext;
        try
        {
            LocalPrefs.InMemoryOnly = true;
            _inMemoryCiphertext = null;
            var sentinel = "s3cr3t-" + Guid.NewGuid().ToString("N");
            var saved = Save("selftest.local", "tester", sentinel, "roundtrip");
            if (_inMemoryCiphertext is null || _inMemoryCiphertext.Length == 0) return false;
            // Ciphertext must never contain plaintext sentinel bytes
            var cipherAscii = Encoding.UTF8.GetString(_inMemoryCiphertext);
            if (cipherAscii.Contains(sentinel, StringComparison.Ordinal)) return false;
            var listed = ListEntries();
            if (listed.Count != 1 || listed[0].Site != "selftest.local" || listed[0].MaskedPassword != "••••••••") return false;
            if (!Delete(saved.Id)) return false;
            return ListEntries().Count == 0;
        }
        finally
        {
            _inMemoryCiphertext = prevMem;
            LocalPrefs.InMemoryOnly = savedMode;
        }
    }

    private static List<StoredLoginRecord> LoadRecordsLocked()
    {
        byte[]? cipher = null;
        if (LocalPrefs.InMemoryOnly)
        {
            cipher = _inMemoryCiphertext;
        }
        else if (File.Exists(StorePath))
        {
            try { cipher = File.ReadAllBytes(StorePath); }
            catch (IOException) { return new(); }
            catch (UnauthorizedAccessException) { return new(); }
        }
        if (cipher is null || cipher.Length == 0) return new();

        byte[]? plain = null;
        try
        {
            plain = Unprotect(cipher);
            if (plain is null || plain.Length == 0) return new();
            return JsonSerializer.Deserialize<List<StoredLoginRecord>>(plain) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return new();
        }
        finally
        {
            if (plain is not null) Array.Clear(plain, 0, plain.Length);
        }
    }

    private static void SaveRecordsLocked(List<StoredLoginRecord> records)
    {
        byte[]? plain = null;
        try
        {
            plain = JsonSerializer.SerializeToUtf8Bytes(records);
            var cipher = Protect(plain);
            if (LocalPrefs.InMemoryOnly)
            {
                _inMemoryCiphertext = cipher;
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
                var tmp = StorePath + ".tmp";
                File.WriteAllBytes(tmp, cipher);
                File.Move(tmp, StorePath, overwrite: true);
            }
        }
        finally
        {
            if (plain is not null) Array.Clear(plain, 0, plain.Length);
        }
    }

    private static byte[] Protect(byte[] plain)
    {
        var inBlob = ToBlob(plain);
        var entBlob = ToBlob(Entropy);
        var outBlob = new DataBlob();
        try
        {
            if (!CryptProtectData(ref inBlob, "TolkienAI Password Vault", ref entBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, ref outBlob))
                throw new InvalidOperationException($"Windows DPAPI encryption failed (0x{Marshal.GetLastWin32Error():X}).");
            var result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            FreeBlob(ref inBlob, wipe: true);
            FreeBlob(ref entBlob, wipe: false);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    private static byte[]? Unprotect(byte[] cipher)
    {
        var inBlob = ToBlob(cipher);
        var entBlob = ToBlob(Entropy);
        var outBlob = new DataBlob();
        try
        {
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, ref outBlob))
                return null;
            var result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            FreeBlob(ref inBlob, wipe: false);
            FreeBlob(ref entBlob, wipe: false);
            if (outBlob.pbData != IntPtr.Zero)
            {
                if (outBlob.cbData > 0) ZeroMemory(outBlob.pbData, outBlob.cbData);
                LocalFree(outBlob.pbData);
            }
        }
    }

    private static DataBlob ToBlob(byte[] bytes)
    {
        if (bytes.Length == 0) return new DataBlob();
        var ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return new DataBlob { cbData = bytes.Length, pbData = ptr };
    }

    private static void FreeBlob(ref DataBlob blob, bool wipe)
    {
        if (blob.pbData == IntPtr.Zero) return;
        if (wipe && blob.cbData > 0) ZeroMemory(blob.pbData, blob.cbData);
        Marshal.FreeHGlobal(blob.pbData);
        blob.pbData = IntPtr.Zero;
        blob.cbData = 0;
    }

    private static void ZeroMemory(IntPtr ptr, int length)
    {
        for (int i = 0; i < length; i++) Marshal.WriteByte(ptr, i, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        uint dwFlags,
        ref DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        ref DataBlob pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        uint dwFlags,
        ref DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private sealed class StoredLoginRecord
    {
        public string Id { get; set; } = "";
        public string Site { get; set; } = "";
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public string Notes { get; set; } = "";
        public string UpdatedAt { get; set; } = "";
    }
}
