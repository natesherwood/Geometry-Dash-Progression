using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace GdCoach.Api.Auth;

public class JwtSettings
{
    public string Secret { get; set; } = "";
    public string Issuer { get; set; } = "gd-coach";
    public string Audience { get; set; } = "gd-coach";
    public int LifetimeHours { get; set; } = 24 * 30;
}

public class JwtTokenService(JwtSettings settings)
{
    public string Issue(long userId, string email)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, email),
        };
        var token = new JwtSecurityToken(
            issuer:   settings.Issuer,
            audience: settings.Audience,
            claims:   claims,
            expires:  DateTime.UtcNow.AddHours(settings.LifetimeHours),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
