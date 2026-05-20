using System.ComponentModel.DataAnnotations;
using GdCoach.Api.Auth;
using GdCoach.Api.Data;
using GdCoach.Api.Data.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Controllers;

[ApiController]
[Route("auth")]
public class AuthController(AppDbContext db, JwtTokenService jwt) : ControllerBase
{
    public record RegisterRequest([Required, EmailAddress] string Email, [Required, MinLength(8)] string Password);
    public record LoginRequest([Required, EmailAddress] string Email, [Required] string Password);
    public record AuthResponse(long UserId, string Email, string Token);

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(new { error = "email_in_use" });

        var user = new User
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            CreatedAt = DateTime.UtcNow,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        return Ok(new AuthResponse(user.Id, user.Email, jwt.Issue(user.Id, user.Email)));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            return Unauthorized(new { error = "invalid_credentials" });

        return Ok(new AuthResponse(user.Id, user.Email, jwt.Issue(user.Id, user.Email)));
    }
}
