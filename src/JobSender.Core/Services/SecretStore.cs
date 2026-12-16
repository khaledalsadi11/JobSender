using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace JobSender.Core.Services;

/// <summary>
/// Stores the SMTP password locally. On Windows it is encrypted with DPAPI (only the current
/// Windows user can decrypt it). On other platforms (macOS / Linux / mobile) it falls back to
/// AES-GCM with a key derived from the local device + user identity.
/// </summary>
public static class SecretStore
{
    private static readonly string FilePath = AppPaths.SecretFile;

    public static bool HasSecret => File.Exists(FilePath) && !string.IsNullOrEmpty(Load());

    public static string? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            byte[] raw = File.ReadAllBytes(FilePath);
            if (raw.Length == 0) return null;
            byte[] plain = OperatingSystem.IsWindows() ? WindowsUnprotect(raw) : AesDecrypt(raw);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(string secret)
    {
        if (string.IsNullOrEmpty(secret)) throw new ArgumentException("Secret cannot be empty.", nameof(secret));
        Directory.CreateDirectory(AppPaths.Root);
        byte[] plain = Encoding.UTF8.GetBytes(secret);
        byte[] cipher = OperatingSystem.IsWindows() ? WindowsProtect(plain) : AesEncrypt(plain);
        File.WriteAllBytes(FilePath, cipher);
    }

    public static void Clear()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }

    // ---------------- AES-GCM fallback (non-Windows) ----------------

    private static byte[] DeriveKey()
    {
        string material = $"JobSender|{Environment.MachineName}|{Environment.UserName}|v1";
        return SHA256.HashData(Encoding.UTF8.GetBytes(material));
    }

    private static byte[] AesEncrypt(byte[] plain)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(12);
        byte[] tag = new byte[16];
        byte[] cipher = new byte[plain.Length];
        using var aes = new AesGcm(DeriveKey(), 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        byte[] result = new byte[nonce.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, result, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, result, nonce.Length + tag.Length, cipher.Length);
        return result;
    }

    private static byte[] AesDecrypt(byte[] data)
    {
        if (data.Length < 28) throw new CryptographicException("Invalid secret file.");
        byte[] nonce = data[..12];
        byte[] tag = data[12..28];
        byte[] cipher = data[28..];
        byte[] plain = new byte[cipher.Length];
        using var aes = new AesGcm(DeriveKey(), 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return plain;
    }

    // ---------------- Windows DPAPI ----------------

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    private const int CryptProtectUiForbidden = 0x1;

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, string? description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description, IntPtr optionalEntropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    private static byte[] WindowsProtect(byte[] plain) => Transform(plain, protect: true);

    private static byte[] WindowsUnprotect(byte[] cipher) => Transform(cipher, protect: false);

    private static byte[] Transform(byte[] input, bool protect)
    {
        var blobIn = new DataBlob { Size = input.Length, Data = Marshal.AllocHGlobal(input.Length) };
        DataBlob blobOut = default;
        try
        {
            Marshal.Copy(input, 0, blobIn.Data, input.Length);
            bool ok = protect
                ? CryptProtectData(ref blobIn, "JobSender SMTP password", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out blobOut)
                : CryptUnprotectData(ref blobIn, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out blobOut);
            if (!ok) throw new CryptographicException($"DPAPI failed with error {Marshal.GetLastWin32Error()}.");
            byte[] result = new byte[blobOut.Size];
            Marshal.Copy(blobOut.Data, result, 0, blobOut.Size);
            return result;
        }
        finally
        {
            if (blobIn.Data != IntPtr.Zero) Marshal.FreeHGlobal(blobIn.Data);
            if (blobOut.Data != IntPtr.Zero) LocalFree(blobOut.Data);
        }
    }
}
