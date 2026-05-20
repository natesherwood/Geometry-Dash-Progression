using GdCoach.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GdCoach.Api.Controllers;

// Dev-only utilities. Keep these endpoints idempotent and side-effect-bounded
// (limit parameter is required) so accidental invocation is cheap.
[ApiController]
[Authorize]
[Route("admin")]
public class AdminController(RecommendationOrchestrator orch, AredlClient aredl) : ControllerBase
{
    [HttpPost("backfill-thumbnails")]
    public async Task<IActionResult> Backfill([FromQuery] int limit = 50, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 500);
        var updated = await orch.BackfillThumbnailsAsync(limit, aredl, ct);
        return Ok(new { requested = limit, updated });
    }
}
