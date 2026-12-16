using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

const string JwtSecret = "super_secret_key_for_lab13_at_least_32_chars!";
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtSecret));

builder.Services.AddDbContext<AppDb>(o => o.UseSqlite("Data Source=lab13.db"));
builder.Services.AddOpenApi();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<AppDb>().Database.EnsureCreated();

app.MapOpenApi();
app.MapScalarApiReference();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();

var passwordHasher = new PasswordHasher<User>();

string HashSha256(string text) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

string CreateJwt(User user)
{
    var token = new JwtSecurityToken(
        claims: [new Claim(ClaimTypes.Name, user.Username)],
        expires: DateTime.UtcNow.AddHours(2),
        signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));
    return new JwtSecurityTokenHandler().WriteToken(token);
}

// ---------- 5.1: SHA-256 без соли ----------
app.MapPost("/sha256/register", async (AuthDto dto, AppDb db) =>
{
    if (await db.Users.AnyAsync(u => u.Username == dto.Username))
        return Results.BadRequest("Пользователь уже существует");

    var user = new User
    {
        Username = dto.Username,
        Method = "SHA256",
        PasswordHash = HashSha256(dto.Password)
    };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Ok(user);
});

app.MapPost("/sha256/login", async (AuthDto dto, AppDb db) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username && u.Method == "SHA256");
    if (user is null || user.PasswordHash != HashSha256(dto.Password))
        return Results.Unauthorized();

    return Results.Ok(new { token = CreateJwt(user) });
});

// ---------- 5.2: SHA-256 + случайная соль ----------
app.MapPost("/salt/register", async (AuthDto dto, AppDb db) =>
{
    if (await db.Users.AnyAsync(u => u.Username == dto.Username))
        return Results.BadRequest("Пользователь уже существует");

    string salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
    var user = new User
    {
        Username = dto.Username,
        Method = "SHA256+Salt",
        Salt = salt,
        PasswordHash = HashSha256(salt + dto.Password)
    };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Ok(user);
});

app.MapPost("/salt/login", async (AuthDto dto, AppDb db) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username && u.Method == "SHA256+Salt");
    if (user is null || user.PasswordHash != HashSha256(user.Salt + dto.Password))
        return Results.Unauthorized();

    return Results.Ok(new { token = CreateJwt(user) });
});

// ---------- 5.3: PasswordHasher<User> ----------
app.MapPost("/hasher/register", async (AuthDto dto, AppDb db) =>
{
    if (await db.Users.AnyAsync(u => u.Username == dto.Username))
        return Results.BadRequest("Пользователь уже существует");

    var user = new User
    {
        Username = dto.Username,
        Method = "PasswordHasher"
    };
    user.PasswordHash = passwordHasher.HashPassword(user, dto.Password);
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Ok(user);
});

app.MapPost("/hasher/login", async (AuthDto dto, AppDb db) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username && u.Method == "PasswordHasher");
    if (user is null)
        return Results.Unauthorized();

    var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, dto.Password);
    if (result == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    return Results.Ok(new { token = CreateJwt(user) });
});

// Просмотр всех записей в БД (удобно выписывать хэши в отчёт)
app.MapGet("/users", async (AppDb db) => await db.Users.ToListAsync());

// Проверка JWT-авторизации
app.MapGet("/me", (ClaimsPrincipal user) => new { username = user.Identity?.Name })
    .RequireAuthorization();

app.Run("http://localhost:5013");

record AuthDto(string Username, string Password);

class User
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string Method { get; set; } = "";
    public string? Salt { get; set; }
    public string PasswordHash { get; set; } = "";
}

class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
}
