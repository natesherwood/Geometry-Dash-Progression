using System.ComponentModel.DataAnnotations;
using GdCoach.Api.Auth;
using GdCoach.Api.Data;
using GdCoach.Api.Data.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Controllers;

[ApiController]
[Authorize]
[Route("attempts")]
public class AttemptsController(AppDbContext db) : ControllerBase
{
    public record AttemptRequest(
        [Required] long GdLevelId,
        [Required, Range(0, 100)] int BestPercent);

    // Upsert: keep the max best_percent seen and increment attempt_count.
    [HttpPost]
    public async Task<IActionResult> Upsert([FromBody] AttemptRequest req)
    {
        var userId = User.GetUserId();

        if (!await db.Levels.AnyAsync(l => l.GdLevelId == req.GdLevelId))
            return NotFound(new { error = "unknown_level" });

        var existing = await db.Attempts
            .FirstOrDefaultAsync(a => a.UserId == userId && a.GdLevelId == req.GdLevelId);

        if (existing is null)
        {
            db.Attempts.Add(new Attempt
            {
                UserId       = userId,
                GdLevelId    = req.GdLevelId,
                BestPercent  = req.BestPercent,
                AttemptCount = 1,
                LastTriedAt  = DateTime.UtcNow,
            });
        }
        else
        {
            existing.BestPercent  = Math.Max(existing.BestPercent, req.BestPercent);
            existing.AttemptCount += 1;
            existing.LastTriedAt  = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
        return Ok();
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var userId = User.GetUserId();
        var rows = await db.Attempts.AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.LastTriedAt)
            .Select(a => new { a.GdLevelId, a.BestPercent, a.AttemptCount, a.LastTriedAt })
            .ToListAsync();
        return Ok(rows);
    }
}
