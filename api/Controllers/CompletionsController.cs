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
[Route("completions")]
public class CompletionsController(AppDbContext db) : ControllerBase
{
    public record CompletionRequest([Required] long GdLevelId, string? Source);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CompletionRequest req)
    {
        var userId = User.GetUserId();

        if (!await db.Levels.AnyAsync(l => l.GdLevelId == req.GdLevelId))
            return NotFound(new { error = "unknown_level" });

        var existing = await db.Completions
            .FirstOrDefaultAsync(c => c.UserId == userId && c.GdLevelId == req.GdLevelId);
        if (existing is not null)
            return Conflict(new { error = "already_completed", existing.Id });

        var c = new Completion
        {
            UserId       = userId,
            GdLevelId    = req.GdLevelId,
            CompletedAt  = DateTime.UtcNow,
            Source       = req.Source == "import" ? "import" : "self",
        };
        db.Completions.Add(c);

        // If user was grinding this one, the attempt is now resolved — drop it.
        var attempt = await db.Attempts
            .FirstOrDefaultAsync(a => a.UserId == userId && a.GdLevelId == req.GdLevelId);
        if (attempt is not null) db.Attempts.Remove(attempt);

        // If this level was an active recommendation, mark it acted_on so the
        // dashboard's "current" set rotates it out and the next refresh
        // generates a fresh slot.
        var matchingRec = await db.Recommendations
            .Where(r => r.UserId == userId
                        && r.GdLevelId == req.GdLevelId
                        && !r.Dismissed
                        && !r.ActedOn)
            .ToListAsync();
        foreach (var r in matchingRec) r.ActedOn = true;

        await db.SaveChangesAsync();
        return Ok(new { c.Id, c.GdLevelId, c.CompletedAt });
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var userId = User.GetUserId();
        var c = await db.Completions.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId);
        if (c is null) return NotFound();

        db.Completions.Remove(c);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var userId = User.GetUserId();
        var rows = await db.Completions.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CompletedAt)
            .Select(c => new { c.Id, c.GdLevelId, c.CompletedAt, c.Source })
            .ToListAsync();
        return Ok(rows);
    }
}
