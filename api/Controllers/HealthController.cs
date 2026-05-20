using GdCoach.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Controllers;

[ApiController]
[Route("health")]
public class HealthController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        try
        {
            var levels = await db.Levels.CountAsync();
            var tiers  = await db.Tiers.CountAsync(t => t.Category == "main");
            return Ok(new { status = "ok", levels, mainTiers = tiers });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { status = "db_error", error = ex.Message });
        }
    }
}
