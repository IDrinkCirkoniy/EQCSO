using System;
using System.IO;
using System.Management;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Listok;

public record SignedLicense(string Payload, string Signature);
public record LicenseData(Guid Id, string Product, string HardwareId, string Edition, DateTime IssuedAt, DateTime? ExpiresAt);

public static class LicenseService
{
    private static readonly string LicenseFile = Path.Combine(AppContext.BaseDirectory, "license.json");
    private static readonly string PublicKeyFile = Path.Combine(AppContext.BaseDirectory, "public.pem");
    private static readonly HttpClient Http = new();

    // Получаем идентификатор оборудования через WMI (серийный номер материнской платы)
    public static string GetHardwareId()
    {
        string serial = "";
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT SerialNumber FROM Win32_BaseBoard");
            foreach (var obj in searcher.Get())
            {
                serial = obj["SerialNumber"]?.ToString()?.Trim() ?? "";
                if (!string.IsNullOrEmpty(serial)) break;
            }
        }
        catch { }

        if (string.IsNullOrEmpty(serial))
            serial = Environment.MachineName;

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serial)));
    }

    // Проверка подписи лицензии публичным ключом RSA и привязки к текущему ПК
    public static bool VerifySignedLicense(SignedLicense signedLicense)
    {
        try
        {
            string publicKey = File.ReadAllText(PublicKeyFile);
            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKey);

            byte[] data = Convert.FromBase64String(signedLicense.Payload);
            byte[] signature = Convert.FromBase64String(signedLicense.Signature);

            bool validSignature = rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
            if (!validSignature)
                return false;

            var license = JsonSerializer.Deserialize<LicenseData>(data);
            if (license is null)
                return false;

            if (license.HardwareId != GetHardwareId())
                return false;

            if (license.ExpiresAt is not null && license.ExpiresAt < DateTime.UtcNow)
                return false;

            return license.Edition == "Professional";
        }
        catch
        {
            return false;
        }
    }

    // Проверка сохранённого файла лицензии при запуске
    public static bool IsProActive()
    {
        if (!File.Exists(LicenseFile)) return false;
        try
        {
            var signed = JsonSerializer.Deserialize<SignedLicense>(File.ReadAllText(LicenseFile));
            return signed != null && VerifySignedLicense(signed);
        }
        catch
        {
            return false;
        }
    }

    // Запрос активации на сервер лицензирования
    public static async Task<(bool Ok, string Message)> ActivateAsync(string productKey, string serverUrl)
    {
        try
        {
            var body = new { Key = productKey.Trim(), HardwareId = GetHardwareId() };
            var response = await Http.PostAsJsonAsync(serverUrl.TrimEnd('/') + "/activate", body);

            if (!response.IsSuccessStatusCode)
            {
                string err = await response.Content.ReadAsStringAsync();
                return (false, $"Сервер отклонил активацию: {err}");
            }

            var signed = await response.Content.ReadFromJsonAsync<SignedLicense>();
            if (signed is null || !VerifySignedLicense(signed))
                return (false, "Подпись лицензии не прошла проверку!");

            File.WriteAllText(LicenseFile, JsonSerializer.Serialize(signed));
            return (true, "Pro-версия успешно активирована!");
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось подключиться к серверу: {ex.Message}");
        }
    }
}
