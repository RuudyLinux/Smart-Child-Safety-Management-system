using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ChildGuard.Application.Interfaces;
using ChildGuard.Domain.Enums;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ChildGuard.Infrastructure.Identity;

public class JwtTokenGenerator : IJwtTokenGenerator, IDriverTokenIssuer
{
    private readonly JwtSettings _settings;

    public JwtTokenGenerator(IOptions<JwtSettings> settings) => _settings = settings.Value;

    /// <summary>Claim naming the activated phone a driver token belongs to.</summary>
    public const string DeviceClaim = "did";

    public (string Token, DateTime ExpiresAtUtc) GenerateToken(int userId, string email, string fullName, AppRole role) =>
        Write(new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, email),
            new Claim(ClaimTypes.Name, fullName),
            new Claim(ClaimTypes.Role, role.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        });

    public (string Token, DateTime ExpiresAtUtc) IssueDriverToken(int driverId, string fullName, int deviceId) =>
        Write(new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, driverId.ToString()),
            new Claim(ClaimTypes.Name, fullName),
            new Claim(ClaimTypes.Role, nameof(AppRole.Driver)),
            new Claim(DeviceClaim, deviceId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        });

    private (string Token, DateTime ExpiresAtUtc) Write(Claim[] claims)
    {
        var expires = DateTime.UtcNow.AddMinutes(_settings.ExpiryMinutes);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.Secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            expires: expires,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
