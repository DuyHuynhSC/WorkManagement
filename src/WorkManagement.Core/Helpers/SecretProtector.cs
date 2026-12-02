using System;
using System.Security.Cryptography;
using System.Text;

namespace WorkManagement.Helpers;

/// <summary>
/// Cung cấp cơ chế mã hóa và giải mã mật khẩu an toàn:
/// - "ENC:DPAPI:": Windows DPAPI (CurrentUser) cho dữ liệu local trên máy cá nhân.
/// - "ENC:AES:": AES-256-GCM với Shared Master Key dùng chung giữa WPF và Web App trên DB tập trung.
/// Tự động nhận diện và tương thích ngược với dữ liệu cũ (plain-text).
/// </summary>
public static class SecretProtector
{
    public const string EncryptedPrefix = "ENC:DPAPI:";
    public const string AesEncryptedPrefix = "ENC:AES:";

    // Entropy cố định riêng cho ứng dụng để tăng cường bảo mật trên cùng tài khoản Windows
    private static readonly byte[] AppEntropy = Encoding.UTF8.GetBytes("WorkManagement.DevOpsHub.SecretEntropy.v1");

    /// <summary>
    /// Shared Master Key hiện hành dùng để mã hóa/giải mã mật khẩu trên DB tập trung (Oracle/SQL Server).
    /// </summary>
    public static string? CurrentSharedMasterKey { get; set; }

    public static bool IsEncrypted(string? value)
    {
        return !string.IsNullOrEmpty(value) &&
               (value.StartsWith(EncryptedPrefix, StringComparison.Ordinal) ||
                value.StartsWith(AesEncryptedPrefix, StringComparison.Ordinal));
    }

    /// <summary>
    /// Mã hóa chuỗi mật khẩu bằng Windows DPAPI (CurrentUser).
    /// Nếu chuỗi rỗng hoặc đã được mã hóa từ trước thì giữ nguyên (Idempotent).
    /// </summary>
    public static string Protect(string? plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return string.Empty;
        }

        if (IsEncrypted(plainText))
        {
            return plainText;
        }

        try
        {
            if (!OperatingSystem.IsWindows())
            {
                return plainText;
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] encryptedBytes = ProtectedData.Protect(plainBytes, AppEntropy, DataProtectionScope.CurrentUser);
            return EncryptedPrefix + Convert.ToBase64String(encryptedBytes);
        }
        catch
        {
            return plainText;
        }
    }

    /// <summary>
    /// Mã hóa chuỗi mật khẩu bằng AES-256-GCM sử dụng Shared Master Key (dùng chung giữa WPF &amp; Web).
    /// Nếu masterKey rỗng, fallback về Protect() (DPAPI).
    /// </summary>
    public static string ProtectShared(string? plainText, string? masterKey)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return string.Empty;
        }

        if (IsEncrypted(plainText))
        {
            return plainText;
        }

        if (string.IsNullOrWhiteSpace(masterKey))
        {
            return Protect(plainText);
        }

        try
        {
            byte[] key = DeriveAesKey(masterKey);
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] nonce = RandomNumberGenerator.GetBytes(12);
            byte[] cipherBytes = new byte[plainBytes.Length];
            byte[] tag = new byte[16];

            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

            byte[] payload = new byte[nonce.Length + tag.Length + cipherBytes.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
            Buffer.BlockCopy(cipherBytes, 0, payload, nonce.Length + tag.Length, cipherBytes.Length);

            return AesEncryptedPrefix + Convert.ToBase64String(payload);
        }
        catch
        {
            return plainText;
        }
    }

    /// <summary>
    /// Mã hóa tự động: nếu có Shared Master Key thì dùng AES-256-GCM, ngược lại dùng DPAPI local.
    /// </summary>
    public static string ProtectAuto(string? plainText, string? masterKey = null)
    {
        string? effectiveKey = !string.IsNullOrWhiteSpace(masterKey) ? masterKey : CurrentSharedMasterKey;
        return !string.IsNullOrWhiteSpace(effectiveKey)
            ? ProtectShared(plainText, effectiveKey)
            : Protect(plainText);
    }

    /// <summary>
    /// Giải mã chuỗi mật khẩu đã được mã hóa bởi <see cref="Protect"/> hoặc <see cref="ProtectShared"/>.
    /// Sử dụng <see cref="CurrentSharedMasterKey"/> nếu là ENC:AES:.
    /// </summary>
    public static string Unprotect(string? storedText) => Unprotect(storedText, CurrentSharedMasterKey);

    /// <summary>
    /// Giải mã chuỗi mật khẩu hỗ trợ ENC:AES:, ENC:DPAPI:, và plain-text.
    /// </summary>
    public static string Unprotect(string? storedText, string? masterKey)
    {
        if (string.IsNullOrEmpty(storedText))
        {
            return string.Empty;
        }

        if (storedText.StartsWith(AesEncryptedPrefix, StringComparison.Ordinal))
        {
            string effectiveKey = !string.IsNullOrWhiteSpace(masterKey) ? masterKey : (CurrentSharedMasterKey ?? string.Empty);
            if (string.IsNullOrWhiteSpace(effectiveKey))
            {
                return string.Empty;
            }

            string base64Payload = storedText.Substring(AesEncryptedPrefix.Length);
            if (string.IsNullOrWhiteSpace(base64Payload))
            {
                return string.Empty;
            }

            try
            {
                byte[] payload = Convert.FromBase64String(base64Payload);
                if (payload.Length < 28) // 12 nonce + 16 tag
                {
                    return string.Empty;
                }

                byte[] key = DeriveAesKey(effectiveKey);
                byte[] nonce = payload[..12];
                byte[] tag = payload[12..28];
                byte[] cipherBytes = payload[28..];
                byte[] plainBytes = new byte[cipherBytes.Length];

                using var aes = new AesGcm(key, 16);
                aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                return string.Empty;
            }
        }

        if (!storedText.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
        {
            return storedText;
        }

        string dpapiPayload = storedText.Substring(EncryptedPrefix.Length);
        if (string.IsNullOrWhiteSpace(dpapiPayload))
        {
            return string.Empty;
        }

        try
        {
            if (!OperatingSystem.IsWindows())
            {
                return string.Empty;
            }

            byte[] encryptedBytes = Convert.FromBase64String(dpapiPayload);
            byte[] plainBytes = ProtectedData.Unprotect(encryptedBytes, AppEntropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch
        {
            return string.Empty;
        }
    }

    public static string GenerateRandomMasterKey()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes);
    }

    private static byte[] DeriveAesKey(string masterKey)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes("WorkManagement.AES.v1:" + masterKey.Trim()));
    }
}
