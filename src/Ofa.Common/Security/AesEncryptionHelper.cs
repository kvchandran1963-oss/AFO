using System.Security.Cryptography;
using System.Text;

namespace Ofa.Common.Security;

/// <summary>
/// Encrypts sensitive tenant DB and GSP/E-Invoice credentials using AES-256-GCM.
/// </summary>
public static class AesEncryptionHelper
{
    public static string Encrypt(string plainText, string masterKeyBase64)
    {
        if (string.IsNullOrEmpty(plainText)) return string.Empty;

        var key = DeriveKey(masterKeyBase64);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize); // 12 bytes
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize]; // 16 bytes

        using var aes = new AesGcm(key, AesGcm.TagByteSizes.MaxSize);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, combined, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, combined, nonce.Length + tag.Length, cipherBytes.Length);
        return Convert.ToBase64String(combined);
    }

    public static string Decrypt(string cipherTextBase64, string masterKeyBase64)
    {
        if (string.IsNullOrEmpty(cipherTextBase64)) return string.Empty;

        var key = DeriveKey(masterKeyBase64);
        var combined = Convert.FromBase64String(cipherTextBase64);
        const int nonceLen = 12;
        const int tagLen = 16;

        var nonce = combined.AsSpan(0, nonceLen);
        var tag = combined.AsSpan(nonceLen, tagLen);
        var cipherBytes = combined.AsSpan(nonceLen + tagLen);
        var plainBytes = new byte[cipherBytes.Length];

        using var aes = new AesGcm(key, tagLen);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }

    private static byte[] DeriveKey(string masterKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(masterKey);
        return SHA256.HashData(Encoding.UTF8.GetBytes(masterKey));
    }
}
