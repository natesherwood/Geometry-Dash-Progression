using GdCoach.Api.Auth;
using GdCoach.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GdCoach.Api.Controllers;

[ApiController]
[Authorize]
[Route("recommendations")]
public class RecommendationsController(RecommendationOrchestrator orch) : ControllerBase
{
    [HttpGet("current")]
    public async Task<IActionResult> Current()
        => Ok(await orch.GetCurrentAsync(User.GetUserId()));

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromQuery] bool force = false)
        => Ok(await orch.RefreshAsync(User.GetUserId(), force));

    [HttpPost("{id:long}/dismiss")]
    public async Task<IActionResult> Dismiss(long id)
        => await orch.DismissAsync(User.GetUserId(), id) ? NoContent() : NotFound();
}
