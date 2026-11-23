using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Thrown when an existing local DPAPI password-vault file exists but cannot be read, decrypted,
/// or parsed. The unreadable file is moved aside to vault-logins.dat.unreadable-&lt;timestamp&gt;
/// (never overwritten) so the user can recover it or explicitly start a fresh local store.
/// </summary>
public sealed class VaultLoginStoreUnreadableException : InvalidOperationException
{
    public string? BackupPath { get; }
    public string UserMessage { get; }

    public VaultLoginStoreUnreadableException(string userMessage, string? backupPath = null, Exception? inner = null)
        : base(userMessage, inner)
    {
        UserMessage = userMessage;
        BackupPath = backupPath;
    }
}

/// <summary>
/// Current-user Windows DPAPI encrypted storage for Password Vault login entries (§2) when the
/// paired service does not yet expose /api/v1/settings/logins.
/// Security boundaries:
///   - Encrypted with CryptProtectData (CRYPTPROTECT_UI_FORBIDDEN, current-user scope).
///   - Plaintext UTF-8 buffers are zeroed via Array.Clear in finally blocks.
///   - ListEntries() never returns plaintext passwords (only masked metadata).
///   - Distinguishes "no file" from an unreadable/corrupt file: unreadable files are quarantined to
///     vault-logins.dat.unreadable-&lt;timestamp&gt; and never silently overwritten.
///   - When LocalPrefs.InMemoryOnly is true (headless self-tests), never touches the owner's disk
///     and still encrypts the in-memory payload with DPAPI.
/// </summary>
public static class DpapiLoginStore
{
    private const uint CryptProtectUiForbidden = 0x1;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TolkienAI.PasswordVault.v1");
    private static readonly object Gate = new();
    private static byte[]? _inMemoryCiphertext;
    private static string? _storePathOverride;
    private static string? _quarantinedBackupPath;
    private static string? _quarantinedReason;

    private static string DefaultStorePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TolkienAI", "vault-logins.dat");

    private static bool UseDisk => _storePathOverride is not null || !LocalPrefs.InMemoryOnly;
    private static string EffectiveStorePath => _storePathOverride ?? DefaultStorePath;

    public static List<VaultLoginEntry> ListEntries()
    {
        lock (Gate)
        {
            var records = LoadRecordsLocked();
            var list = records.Select(r => new VaultLoginEntry
            {
                Id = r.Id,
                Site = r.Site,
                Username = r.Username,
                MaskedPassword = "••••••••",
                Notes = r.Notes,
                UpdatedAt = r.UpdatedAt,
                Source = "local_dpapi",
            }).ToList();
            foreach (var r in records) r.Password = "";
            return list;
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

    /// <summary>
    /// Clears the in-memory quarantine latch after the user explicitly chooses to start a fresh local store.
    /// Never deletes or modifies any preserved vault-logins.dat.unreadable-* backup file.
    /// </summary>
    public static string? AcknowledgeUnreadableAndStartFresh()
    {
        lock (Gate)
        {
            var prev = _quarantinedBackupPath;
            _quarantinedBackupPath = null;
            _quarantinedReason = null;
            if (!UseDisk) _inMemoryCiphertext = null;
            return prev == "(in-memory)" ? null : prev;
        }
    }

    /// <summary>Used only by SelfTest to verify real Win32 DPAPI round-trip encryption &amp; zeroing.</summary>
    internal static bool SelfTestRoundTrip()
    {
        var savedMode = LocalPrefs.InMemoryOnly;
        var prevMem = _inMemoryCiphertext;
        var prevOverride = _storePathOverride;
        var prevQuarantine = _quarantinedBackupPath;
        var prevReason = _quarantinedReason;
        try
        {
            LocalPrefs.InMemoryOnly = true;
            _storePathOverride = null;
            _inMemoryCiphertext = null;
            _quarantinedBackupPath = null;
            _quarantinedReason = null;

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
            _storePathOverride = prevOverride;
            _quarantinedBackupPath = prevQuarantine;
            _quarantinedReason = prevReason;
            LocalPrefs.InMemoryOnly = savedMode;
        }
    }

    /// <summary>
    /// Used only by SelfTest (against an isolated temp folder, never the owner's %LOCALAPPDATA%) to verify:
    ///   1. Missing file returns empty without error.
    ///   2. Undecryptable DPAPI bytes are moved to vault-logins.dat.unreadable-&lt;timestamp&gt; and never overwritten.
    ///   3. Corrupt JSON inside valid DPAPI ciphertext is also moved to vault-logins.dat.unreadable-&lt;timestamp&gt; and never overwritten.
    ///   4. Subsequent Save refuses to overwrite until AcknowledgeUnreadableAndStartFresh() is called, and the backup remains intact.
    /// </summary>
    internal static bool SelfTestUnreadablePreserved()
    {
        var savedMode = LocalPrefs.InMemoryOnly;
        var prevMem = _inMemoryCiphertext;
        var prevOverride = _storePathOverride;
        var prevQuarantine = _quarantinedBackupPath;
        var prevReason = _quarantinedReason;
        var tempDir = Path.Combine(Path.GetTempPath(), "TolkienAI-dpapi-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            var testPath = Path.Combine(tempDir, "vault-logins.dat");
            _storePathOverride = testPath;
            _quarantinedBackupPath = null;
            _quarantinedReason = null;

            // 1. Missing file -> empty list, no throw.
            if (ListEntries().Count != 0) return false;

            // 2. Undecryptable DPAPI bytes -> quarantined, not overwritten, Save throws.
            var bogusBytes = Encoding.UTF8.GetBytes("not-a-valid-dpapi-blob-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(testPath, bogusBytes);
            string? backup1 = null;
            try
            {
                Save("overwrite-attempt.local", "alice", "pw123");
                return false; // must NOT silently overwrite
            }
            catch (VaultLoginStoreUnreadableException ex)
            {
                backup1 = ex.BackupPath;
                if (string.IsNullOrWhiteSpace(backup1) || !File.Exists(backup1)) return false;
                if (!Path.GetFileName(backup1).StartsWith("vault-logins.dat.unreadable-", StringComparison.Ordinal)) return false;
                if (!ex.UserMessage.Contains(Path.GetFileName(backup1), StringComparison.Ordinal)) return false;
            }
            if (File.Exists(testPath)) return false; // original path must not have been overwritten
            if (!File.ReadAllBytes(backup1!).SequenceEqual(bogusBytes)) return false;

            // A second Save before explicit acknowledgement must STILL refuse rather than silently starting empty.
            var secondRefused = false;
            try { Save("second-attempt.local", "alice", "pw123"); }
            catch (VaultLoginStoreUnreadableException) { secondRefused = true; }
            if (!secondRefused || File.Exists(testPath)) return false;

            // After explicit acknowledgement, Save works and the quarantined backup remains intact.
            var ackBackup = AcknowledgeUnreadableAndStartFresh();
            if (ackBackup != backup1 || !File.Exists(backup1!)) return false;
            var fresh = Save("fresh.local", "bob", "pw456");
            if (fresh.Site != "fresh.local" || !File.Exists(testPath) || !File.Exists(backup1!)) return false;

            // 3. Valid DPAPI ciphertext containing corrupt JSON -> quarantined, not overwritten.
            var corruptPlain = Encoding.UTF8.GetBytes("{corrupt-json");
            var corruptCipher = Protect(corruptPlain);
            Array.Clear(corruptPlain, 0, corruptPlain.Length);
            File.WriteAllBytes(testPath, corruptCipher);
            string? backup2 = null;
            try
            {
                ListEntries();
                return false; // must NOT silently return empty
            }
            catch (VaultLoginStoreUnreadableException ex)
            {
                backup2 = ex.BackupPath;
                if (string.IsNullOrWhiteSpace(backup2) || !File.Exists(backup2) || backup2 == backup1) return false;
                if (!Path.GetFileName(backup2).StartsWith("vault-logins.dat.unreadable-", StringComparison.Ordinal)) return false;
            }
            if (File.Exists(testPath)) return false;
            if (!File.ReadAllBytes(backup2!).SequenceEqual(corruptCipher)) return false;
            if (!File.Exists(backup1!)) return false;

            return true;
        }
        finally
        {
            _inMemoryCiphertext = prevMem;
            _storePathOverride = prevOverride;
            _quarantinedBackupPath = prevQuarantine;
            _quarantinedReason = prevReason;
            LocalPrefs.InMemoryOnly = savedMode;
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch (IOException) { }
        }
    }

    private static List<StoredLoginRecord> LoadRecordsLocked()
    {
        if (!UseDisk)
        {
            if (_quarantinedReason is not null)
                throw new VaultLoginStoreUnreadableException(BuildUserMessage(_quarantinedReason, _quarantinedBackupPath), null);
            if (_inMemoryCiphertext is null) return new();
            if (_inMemoryCiphertext.Length == 0)
                throw QuarantineAndThrowLocked(null, "the local login store is empty or corrupted");
            return DecryptAndParseLocked(_inMemoryCiphertext, pathForQuarantine: null);
        }

        var path = EffectiveStorePath;
        if (!File.Exists(path))
        {
            // Distinguish "genuinely no file yet" from "we just moved an unreadable file aside and
            // the user has not restored it or explicitly chosen to start fresh".
            if (_quarantinedBackupPath is not null && _quarantinedReason is not null)
                throw new VaultLoginStoreUnreadableException(BuildUserMessage(_quarantinedReason, _quarantinedBackupPath), _quarantinedBackupPath);
            return new();
        }

        byte[] cipher;
        try
        {
            cipher = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var msg = $"Could not open your local password vault file ({ex.Message}). " +
                      "Your file was kept in place and was not overwritten. Close any program using vault-logins.dat or check file permissions, then choose Retry.";
            throw new VaultLoginStoreUnreadableException(msg, path, ex);
        }

        if (cipher.Length == 0)
            throw QuarantineAndThrowLocked(path, "the file is empty or truncated");

        return DecryptAndParseLocked(cipher, pathForQuarantine: path);
    }

    private static List<StoredLoginRecord> DecryptAndParseLocked(byte[] cipher, string? pathForQuarantine)
    {
        byte[]? plain = null;
        try
        {
            plain = Unprotect(cipher);
            if (plain is null || plain.Length == 0)
                throw QuarantineAndThrowLocked(pathForQuarantine,
                    "Windows DPAPI could not decrypt it — this can happen after a Windows profile or key change, or if the file was damaged");

            var parsed = JsonSerializer.Deserialize<List<StoredLoginRecord>>(plain);
            if (parsed is null)
                throw QuarantineAndThrowLocked(pathForQuarantine, "the decrypted login data was empty or malformed");

            _quarantinedBackupPath = null;
            _quarantinedReason = null;
            return parsed;
        }
        catch (VaultLoginStoreUnreadableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            throw QuarantineAndThrowLocked(pathForQuarantine, "the login file contains corrupted JSON", ex);
        }
        finally
        {
            if (plain is not null) Array.Clear(plain, 0, plain.Length);
        }
    }

    private static VaultLoginStoreUnreadableException QuarantineAndThrowLocked(string? path, string reason, Exception? inner = null)
    {
        string? backupPath = null;
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");
            var candidate = $"{path}.unreadable-{stamp}";
            var suffix = 1;
            while (File.Exists(candidate))
            {
                candidate = $"{path}.unreadable-{stamp}-{suffix}";
                suffix++;
            }
            try
            {
                File.Move(path, candidate, overwrite: false);
                backupPath = candidate;
            }
            catch (Exception moveEx) when (moveEx is IOException or UnauthorizedAccessException)
            {
                var stuckMsg = $"Could not read your local password vault file ({reason}), and could not move it aside ({moveEx.Message}). " +
                               "Your file was left untouched and not overwritten. Back up vault-logins.dat manually, then choose Retry.";
                return new VaultLoginStoreUnreadableException(stuckMsg, path, inner ?? moveEx);
            }
        }
        _quarantinedBackupPath = backupPath ?? "(in-memory)";
        _quarantinedReason = reason;
        return new VaultLoginStoreUnreadableException(BuildUserMessage(reason, backupPath), backupPath, inner);
    }

    private static string BuildUserMessage(string reason, string? backupPath)
    {
        if (!string.IsNullOrEmpty(backupPath) && backupPath != "(in-memory)")
        {
            var fileName = Path.GetFileName(backupPath);
            return $"Could not read your local password vault file ({reason}). " +
                   $"Your existing file was kept safe as {fileName} and was not overwritten. " +
                   $"To recover it, sign into the Windows account that created it and rename {fileName} back to vault-logins.dat, " +
                   $"or choose \"Start fresh local vault\" below to begin a new encrypted list while keeping the backup.";
        }
        return $"Could not read the local password vault data ({reason}). " +
               "Nothing was overwritten. Choose \"Start fresh local vault\" below to begin a new encrypted list.";
    }

    private static void SaveRecordsLocked(List<StoredLoginRecord> records)
    {
        byte[]? plain = null;
        try
        {
            plain = JsonSerializer.SerializeToUtf8Bytes(records);
            var cipher = Protect(plain);
            if (!UseDisk)
            {
                _inMemoryCiphertext = cipher;
            }
            else
            {
                var path = EffectiveStorePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var tmp = path + ".tmp";
                File.WriteAllBytes(tmp, cipher);
                File.Move(tmp, path, overwrite: true);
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
