using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Seals connector credentials in Windows Credential Manager (advapi32 CredWriteW / CredReadW / CredDeleteW,
/// DPAPI-encrypted for the current Windows user under target "TolkienAI/connector/{id}").
/// Nothing is ever written to plain files, LocalPrefs.json, or logs.
/// </summary>
public sealed class ConnectorCredentialStore : IConnectorSecretStore
{
    public const string TargetPrefix = "TolkienAI/connector/";
    private const int CredTypeGeneric = 1;
    private const int CredPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    private readonly string _prefix;

    public ConnectorCredentialStore(string prefix = TargetPrefix) => _prefix = prefix;

    private string TargetFor(string connectorId)
    {
        var clean = new string((connectorId ?? "").Trim().ToLowerInvariant()
            .Where(c => char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-').ToArray());
        if (string.IsNullOrEmpty(clean)) throw new ArgumentException("Invalid connector id.", nameof(connectorId));
        return _prefix + clean;
    }

    public ConnectorSecret? Load(string connectorId)
    {
        var target = TargetFor(connectorId);
        if (!CredRead(target, CredTypeGeneric, 0, out var ptr))
        {
            var err = Marshal.GetLastWin32Error();
            if (err == ErrorNotFound) return null;
            throw new Win32Exception(err);
        }
        try
        {
            var cred = Marshal.PtrToStructure<Credential>(ptr);
            if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0) return null;
            var bytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
            var secret = Encoding.UTF8.GetString(bytes);
            Array.Clear(bytes);
            var account = cred.UserName == IntPtr.Zero ? "" : (Marshal.PtrToStringUni(cred.UserName) ?? "");
            return string.IsNullOrEmpty(secret) ? null : new ConnectorSecret(connectorId, account, secret);
        }
        finally
        {
            CredFree(ptr);
        }
    }

    public void Save(ConnectorSecret secret)
    {
        if (string.IsNullOrWhiteSpace(secret.Secret))
            throw new ArgumentException("Connector secret must not be empty.", nameof(secret));

        var targetStr = TargetFor(secret.ConnectorId);
        var secretBytes = Encoding.UTF8.GetBytes(secret.Secret);
        var blob = Marshal.AllocHGlobal(secretBytes.Length);
        var target = Marshal.StringToHGlobalUni(targetStr);
        var comment = Marshal.StringToHGlobalUni("TolkienAI connector credential");
        var user = Marshal.StringToHGlobalUni(string.IsNullOrWhiteSpace(secret.Account) ? secret.ConnectorId : secret.Account);
        try
        {
            Marshal.Copy(secretBytes, 0, blob, secretBytes.Length);
            var cred = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = target,
                Comment = comment,
                CredentialBlobSize = secretBytes.Length,
                CredentialBlob = blob,
                Persist = CredPersistLocalMachine,
                UserName = user,
            };
            if (!CredWrite(ref cred, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            Array.Clear(secretBytes);
            Marshal.FreeHGlobal(blob);
            Marshal.FreeHGlobal(target);
            Marshal.FreeHGlobal(comment);
            Marshal.FreeHGlobal(user);
        }
    }

    public void Clear(string connectorId)
    {
        var target = TargetFor(connectorId);
        if (!CredDelete(target, CredTypeGeneric, 0))
        {
            var err = Marshal.GetLastWin32Error();
            if (err != ErrorNotFound) throw new Win32Exception(err);
        }
    }

    public void ClearAll()
    {
        foreach (var id in ConnectorsCatalog.CoreIds)
        {
            try { Clear(id); } catch { }
        }
    }

    public bool HasSecret(string connectorId) => Load(connectorId) is not null;

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public long LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref Credential credential, int flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern void CredFree(IntPtr buffer);
}
