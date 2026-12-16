using System.Security.Cryptography;
using System.Text;

namespace Lab14;

public static class CryptoHelper
{
    // Общий ключ для задания 5.1 (симметричное шифрование AES)
    public static readonly byte[] SharedAesKey =
        SHA256.HashData(Encoding.UTF8.GetBytes("Lab14_Shared_AES_Key_2026"));

    public static byte[] GenerateAesKey() => RandomNumberGenerator.GetBytes(32);

    // AES шифрование: [16 байт IV] + [шифротекст] -> Base64
    public static string EncryptAes(string plainText, byte[] key)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        aes.GenerateIV();

        byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
        byte[] cipherBytes = aes.EncryptCbc(plainBytes, aes.IV);

        byte[] result = new byte[aes.IV.Length + cipherBytes.Length];
        Buffer.BlockCopy(aes.IV, 0, result, 0, aes.IV.Length);
        Buffer.BlockCopy(cipherBytes, 0, result, aes.IV.Length, cipherBytes.Length);
        return Convert.ToBase64String(result);
    }

    // AES дешифрование: извлекаем IV и расшифровываем
    public static string DecryptAes(string base64, byte[] key)
    {
        byte[] all = Convert.FromBase64String(base64);
        byte[] iv = all[..16];
        byte[] cipherBytes = all[16..];

        using var aes = Aes.Create();
        aes.Key = key;
        byte[] plainBytes = aes.DecryptCbc(cipherBytes, iv);
        return Encoding.UTF8.GetString(plainBytes);
    }

    // RSA шифрование AES-ключа публичным ключом
    public static string EncryptKeyWithRsa(byte[] aesKey, string publicKeyBase64)
    {
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64), out _);
        byte[] encrypted = rsa.Encrypt(aesKey, RSAEncryptionPadding.OaepSHA256);
        return Convert.ToBase64String(encrypted);
    }

    // RSA дешифрование AES-ключа приватным ключом
    public static byte[] DecryptKeyWithRsa(string encryptedKeyBase64, RSA privateRsa)
    {
        byte[] encrypted = Convert.FromBase64String(encryptedKeyBase64);
        return privateRsa.Decrypt(encrypted, RSAEncryptionPadding.OaepSHA256);
    }
}
