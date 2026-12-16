using System.Security.Cryptography;
using System.Text.Json;
using LicenseServer;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<LicenseDb>(o => o.UseSqlite("Data Source=licenses.db"));
builder.Services.AddOpenApi();

var app = builder.Build();

// Создаём БД и генерируем стартовый набор ключей, если таблица пуста
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LicenseDb>();
    db.Database.EnsureCreated();

    if (!db.Keys.Any())
    {
        for (int i = 0; i < 5; i++)
            db.Keys.Add(new ProductKey { Key = ProductKeyGenerator.Generate() });
        db.SaveChanges();
    }

    Console.WriteLine("=== Ключи в базе данных ===");
    foreach (var k in db.Keys.ToList())
        Console.WriteLine($"  {k.Key}  |  HWID: {k.HardwareId ?? "(свободен)"}");
}

// Загружаем приватный ключ RSA (3072 бит)
string privateKeyPath = Path.Combine(AppContext.BaseDirectory, "private.pem");
string privateKeyPem = File.ReadAllText(privateKeyPath);

app.MapOpenApi();
app.MapScalarApiReference();
app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();

// Просмотр всех ключей
app.MapGet("/keys", async (LicenseDb db) => await db.Keys.ToListAsync());

// Генерация новых ключей
app.MapPost("/keys/generate", async (int? count, LicenseDb db) =>
{
    int n = Math.Clamp(count ?? 5, 1, 50);
    var created = new List<ProductKey>();
    for (int i = 0; i < n; i++)
    {
        var item = new ProductKey { Key = ProductKeyGenerator.Generate() };
        db.Keys.Add(item);
        created.Add(item);
    }
    await db.SaveChangesAsync();
    return Results.Ok(created);
});

// Активация лицензии по ключу и HardwareId
app.MapPost("/activate", async (ActivateRequest req, LicenseDb db) =>
{
    var keyEntry = await db.Keys.FirstOrDefaultAsync(k => k.Key == req.Key.Trim().ToUpper());
    if (keyEntry is null)
        return Results.BadRequest(new { error = "Ключ не найден" });

    if (keyEntry.HardwareId != null && keyEntry.HardwareId != req.HardwareId)
        return Results.BadRequest(new { error = "Ключ уже активирован на другом компьютере" });

    // Привязываем ключ к оборудованию, если он ещё свободен
    if (keyEntry.HardwareId == null)
    {
        keyEntry.HardwareId = req.HardwareId;
        keyEntry.LicenseId = Guid.NewGuid();
        keyEntry.ActivatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    var license = new LicenseData(
        Id: keyEntry.LicenseId ?? Guid.NewGuid(),
        Product: "Listok",
        HardwareId: keyEntry.HardwareId,
        Edition: "Professional",
        IssuedAt: keyEntry.ActivatedAt ?? DateTime.UtcNow,
        ExpiresAt: null);

    // Подписываем данные лицензии приватным ключом RSA (SHA-256 + PSS)
    byte[] data = JsonSerializer.SerializeToUtf8Bytes(license);
    using var rsa = RSA.Create();
    rsa.ImportFromPem(privateKeyPem);
    byte[] signature = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

    return Results.Ok(new SignedLicense(
        Convert.ToBase64String(data),
        Convert.ToBase64String(signature)));
});

app.Run("http://localhost:5055");

record ActivateRequest(string Key, string HardwareId);
record LicenseData(Guid Id, string Product, string HardwareId, string Edition, DateTime IssuedAt, DateTime? ExpiresAt);
record SignedLicense(string Payload, string Signature);

class ProductKey
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public string? HardwareId { get; set; }
    public Guid? LicenseId { get; set; }
    public DateTime? ActivatedAt { get; set; }
}

class LicenseDb(DbContextOptions<LicenseDb> options) : DbContext(options)
{
    public DbSet<ProductKey> Keys => Set<ProductKey>();
}
