using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AutoStock.Application.Abstractions;
using AutoStock.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AutoStock.Infrastructure.Services;

/// <summary>PBKDF2 de ASP.NET Identity (formato v3, 100 000 iteraciones, SHA-512).</summary>
public sealed class PasswordHasher : IPasswordHasher
{
    private static readonly PasswordHasher<object> Inner = new();
    private static readonly object Subject = new();
    public string Hash(string password) => Inner.HashPassword(Subject, password);
    public bool Verify(string hash, string password) => Inner.VerifyHashedPassword(Subject, hash, password) != PasswordVerificationResult.Failed;
}

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "autostock";
    public string Audience { get; set; } = "autostock-web";
    /// <summary>Clave HMAC de al menos 32 caracteres (variable JWT__KEY).</summary>
    public string Key { get; set; } = "";
    public int AccessMinutes { get; set; } = 15;
    public int RefreshDays { get; set; } = 14;
}

public static class Claims
{
    public const string PrincipalType = "ptype";
    public const string Role = "role";
    public const string Stamp = "stamp";
    /// <summary>Autorepuesto (tenant) de la persona.</summary>
    public const string Tenant = "local";
}

/// <summary>Token de acceso corto (JWT) y refresh opaco rotativo. En la base solo hay hashes.</summary>
public sealed class TokenService(IOptions<JwtOptions> options) : ITokenService
{
    private readonly JwtOptions o = options.Value;

    public TimeSpan AccessLifetime => TimeSpan.FromMinutes(o.AccessMinutes);
    public TimeSpan RefreshLifetime => TimeSpan.FromDays(o.RefreshDays);

    public string CreateAccessToken(Guid principalId, PrincipalType type, string name, string? email, Role? role, string securityStamp, Guid? tenantId)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, principalId.ToString()),
            new(JwtRegisteredClaimNames.Name, name),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(Claims.PrincipalType, type == PrincipalType.Support ? "support" : "user"),
            new(Claims.Stamp, securityStamp),
        };
        if (email is not null) claims.Add(new Claim(JwtRegisteredClaimNames.Email, email));
        if (role is { } r) claims.Add(new Claim(Claims.Role, r.ToString().ToLowerInvariant()));
        if (tenantId is { } t) claims.Add(new Claim(Claims.Tenant, t.ToString()));
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)), SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Issuer, Audience = o.Audience, Subject = new ClaimsIdentity(claims), IssuedAt = now, NotBefore = now,
            Expires = now.Add(AccessLifetime), SigningCredentials = creds,
        });
    }

    public string NewOpaqueToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
