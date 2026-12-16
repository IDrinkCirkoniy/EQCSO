using System.Security.Cryptography;

namespace LicenseServer;

public static class ProductKeyGenerator
{
    private const string Chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    // Генерация ключа в формате XXXX-XXXX-XXXX
    public static string Generate()
    {
        return $"{Block()}-{Block()}-{Block()}";
    }

    private static string Block()
    {
        char[] buf = new char[4];
        for (int i = 0; i < 4; i++)
            buf[i] = Chars[RandomNumberGenerator.GetInt32(Chars.Length)];
        return new string(buf);
    }
}
