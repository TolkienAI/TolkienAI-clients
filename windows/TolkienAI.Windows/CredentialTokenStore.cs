using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using TolkienAI.Client;

namespace TolkienAI.Windows;

/// <summary>
/// Keeps the pairing in Windows Credential Manager (a generic credential, local
/// machine persistence, encrypted by Windows for this user). The token is the
/// credential's secret; the node id is its user name; the base address is its
/// comment. Nothing is written to a file by this app.
/// </summary>
public sealed class CredentialTokenStore : ITokenStore
{
    public const string DefaultTarget = "TolkienAI/pairing";
    private const int CredTypeGeneric = 1;
    private readonly string Target;

    /// <param name="target">Credential name; only the self-test passes another one.</param>
    public CredentialTokenStore(string target = DefaultTarget) => Target = target;

    private const int CredPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    public Pairing? Load()
    {
        if (!CredRead(Target, CredTypeGeneric, 0, out var ptr))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == ErrorNotFound) return null;
            throw new Win32Exception(error);
        }
        try
        {
            var cred = Marshal.PtrToStructure<Credential>(ptr);
            if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0) return null;
            var bytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
            var token = Encoding.UTF8.GetString(bytes);
            Array.Clear(bytes);
            var baseUrl = cred.Comment is null ? null : Marshal.PtrToStringUni(cred.Comment.Value);
            var nodeId = cred.UserName is null ? null : Marshal.PtrToStringUni(cred.UserName.Value);
            return string.IsNullOrEmpty(baseUrl) ? null : new Pairing(baseUrl, nodeId ?? "", token);
        }
        finally
        {
            CredFree(ptr);
        }
    }

    public void Save(Pairing pairing)
    {
        var secret = Encoding.UTF8.GetBytes(pairing.Token);
        var blob = Marshal.AllocHGlobal(secret.Length);
        var target = Marshal.StringToHGlobalUni(Target);
        var comment = Marshal.StringToHGlobalUni(pairing.BaseUrl);
        var user = Marshal.StringToHGlobalUni(string.IsNullOrEmpty(pairing.NodeId) ? "node" : pairing.NodeId);
        try
        {
            Marshal.Copy(secret, 0, blob, secret.Length);
            var cred = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = target,
                Comment = comment,
                CredentialBlobSize = secret.Length,
                CredentialBlob = blob,
                Persist = CredPersistLocalMachine,
                UserName = user,
            };
            if (!CredWrite(ref cred, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            Array.Clear(secret);
            Marshal.FreeHGlobal(blob);
            Marshal.FreeHGlobal(target);
            Marshal.FreeHGlobal(comment);
            Marshal.FreeHGlobal(user);
        }
    }

    public void Clear()
    {
        if (!CredDelete(Target, CredTypeGeneric, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != ErrorNotFound) throw new Win32Exception(error);
        }
    }

    // CREDENTIALW from wincred.h. Nullable IntPtr is not blittable, so plain IntPtr is used
    // and wrapped by the two helper properties below.
    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public IntPtr TargetName;
        private IntPtr _comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        private IntPtr _userName;

        public IntPtr? Comment
        {
            readonly get => _comment == IntPtr.Zero ? null : _comment;
            set => _comment = value ?? IntPtr.Zero;
        }

        public IntPtr? UserName
        {
            readonly get => _userName == IntPtr.Zero ? null : _userName;
            set => _userName = value ?? IntPtr.Zero;
        }
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref Credential credential, int flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll", SetLastError = false)]
    private static extern void CredFree(IntPtr buffer);
}
