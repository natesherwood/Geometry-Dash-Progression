using GdCoach.Api.Auth;
using GdCoach.Api.Data;
using GdCoach.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Controllers;

[ApiController]
[Authorize]
[Route("users/me")]
public class MeController(
    AppDbContext db,
    SkillProfileService profiles,
    CandidateService candidates) : ControllerBase
{
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        var userId   = User.GetUserId();
        var profile  = await profiles.GetProfileAsync(userId);
        var standing = await profiles.GetTierStandingAsync(userId);
        return Ok(new
        {
            profile.CompletionCount,
            Skills          = profile.Normalized,
            RawSkills       = profile.Raw,
            StrongSkills    = profile.StrongSkills,
            WeakSkills      = profile.WeakSkills,
            Tier            = new
            {
                Current        = standing.CurrentTierName,
                CurrentSaveId  = standing.CurrentTierSaveId,
                Next           = standing.NextTierName,
                NextSaveId     = standing.NextTierSaveId,
                CompletedHere  = standing.CompletedInCurrent,
                RequiredHere   = standing.ReqLevelsCurrent,
                CompletedNext  = standing.CompletedInNext,
                RequiredNext   = standing.ReqLevelsNext,
            },
        });
    }

    // Preview the deterministic shortlist. The LLM agent will consume this and
    // produce the final per-slot picks + reasoning; for now we expose it raw so
    // the recommender can be verified without an Anthropic key.
    [HttpGet("candidates")]
    public async Task<IActionResult> GetCandidates()
    {
        var userId = User.GetUserId();
        var sl     = await candidates.BuildAsync(userId);
        return Ok(new
        {
            Profile = sl.Profile.Normalized,
            Tier    = sl.Standing.CurrentTierName,
            Strong  = sl.Profile.StrongSkills,
            Weak    = sl.Profile.WeakSkills,
            Comfort = sl.Comfort,
            Stretch = sl.Stretch,
            Reach   = sl.Reach,
        });
    }

    // Per-completion cumulative skill series. We don't maintain `skill_snapshots`
    // as a daily job yet; instead we synthesize the series from the user's
    // completion stream on demand. With <100 completions per user this is cheap.
    public record SnapshotPoint(DateTime At, int CompletionCount, Dictionary<string, int> Skills);

    [HttpGet("snapshot-history")]
    public async Task<ActionResult<List<SnapshotPoint>>> GetSnapshotHistory()
    {
        var userId = User.GetUserId();

        var completions = await db.Completions.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.CompletedAt)
            .Select(c => new { c.GdLevelId, c.CompletedAt })
            .ToListAsync();

        if (completions.Count == 0) return Ok(new List<SnapshotPoint>());

        var ids = completions.Select(c => c.GdLevelId).Distinct().ToList();
        var ratings = await db.LevelSkillRatings.AsNoTracking()
            .Where(r => ids.Contains(r.GdLevelId))
            .ToListAsync();
        var ratingsByLevel = ratings
            .GroupBy(r => r.GdLevelId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Skill, x => x.Rating));

        var running = SkillProfileService.Skills.ToDictionary(s => s, _ => 0);
        var points  = new List<SnapshotPoint>(completions.Count);
        for (var i = 0; i < completions.Count; i++)
        {
            var c = completions[i];
            if (ratingsByLevel.TryGetValue(c.GdLevelId, out var lvl))
            {
                foreach (var (skill, rating) in lvl) running[skill] += rating;
            }
            points.Add(new SnapshotPoint(c.CompletedAt, i + 1, new Dictionary<string, int>(running)));
        }
        return Ok(points);
    }

    // Per-tier completion breakdown for the Profile page.
    public record TierBreakdown(string SaveId, string Name, int Ord, int? ReqLevels, int Completed);

    [HttpGet("tier-breakdown")]
    public async Task<ActionResult<List<TierBreakdown>>> GetTierBreakdown()
    {
        var userId = User.GetUserId();

        var ladder = await db.Tiers.AsNoTracking()
            .Where(t => t.Category == "main")
            .OrderBy(t => t.Ord)
            .Select(t => new { t.SaveId, t.Name, t.Ord, t.ReqLevels })
            .ToListAsync();

        var counts = (await (
            from c in db.Completions
            where c.UserId == userId
            join tl in db.TierLevels on c.GdLevelId equals tl.GdLevelId
            join t  in db.Tiers      on tl.SaveId   equals t.SaveId
            where t.Category == "main"
            group c by tl.SaveId into g
            select new { SaveId = g.Key, N = g.Count() }
        ).ToListAsync()).ToDictionary(x => x.SaveId, x => x.N);

        return Ok(ladder.Select(t => new TierBreakdown(
            t.SaveId, t.Name, t.Ord, t.ReqLevels,
            counts.GetValueOrDefault(t.SaveId, 0))).ToList());
    }
}
