using GdCoach.Api.Data;
using GdCoach.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Controllers;

[ApiController]
[Route("levels")]
public class LevelsController(AppDbContext db, AredlClient aredl) : ControllerBase
{
    public record LevelSummary(
        long GdLevelId, string Name, int? Difficulty, int? AredlPosition,
        string Source, string? Tier, string? ThumbnailUrl, IReadOnlyList<string> Tags);

    public record LevelsPage(int Page, int PerPage, int Total, IReadOnlyList<LevelSummary> Items);

    [HttpGet]
    public async Task<ActionResult<LevelsPage>> Get(
        [FromQuery] string? tier,
        [FromQuery] string? skill,
        [FromQuery] string? source,
        [FromQuery] string? q,
        [FromQuery] int page    = 1,
        [FromQuery] int perPage = 50)
    {
        page    = Math.Max(1, page);
        perPage = Math.Clamp(perPage, 1, 200);

        var query = db.Levels.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(source))
        {
            // 'aredl' means "appears on AREDL" — includes levels that are also
            // in GDDP (source='both'). 'gddp' is the complementary case.
            query = source switch
            {
                "aredl" => query.Where(l => l.AredlPosition != null),
                "gddp"  => query.Where(l => l.Source != "aredl"),
                _       => query.Where(l => l.Source == source),
            };
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = query.Where(l => EF.Functions.ILike(l.Name, pattern));
        }

        if (!string.IsNullOrWhiteSpace(tier))
        {
            var saveId = tier.Trim().ToLowerInvariant();
            query = from l in query
                    join tl in db.TierLevels on l.GdLevelId equals tl.GdLevelId
                    where tl.SaveId == saveId
                    select l;
        }

        if (!string.IsNullOrWhiteSpace(skill))
        {
            var s = skill.Trim();
            query = from l in query
                    join r in db.LevelSkillRatings on l.GdLevelId equals r.GdLevelId
                    where r.Skill == s && r.Rating > 0
                    select l;
        }

        var total = await query.CountAsync();

        // Order by AREDL rank when that's the lens; otherwise by GD level id.
        var ordered = source == "aredl"
            ? query.OrderBy(l => l.AredlPosition).ThenBy(l => l.GdLevelId)
            : query.OrderBy(l => l.GdLevelId);

        var pageLevels = await ordered
            .Skip((page - 1) * perPage).Take(perPage)
            .Select(l => new { l.GdLevelId, l.Name, l.Difficulty, l.AredlPosition, l.Source, l.ThumbnailUrl })
            .ToListAsync();

        var ids = pageLevels.Select(x => x.GdLevelId).ToList();

        var mainTierByLevel = await (
            from tl in db.TierLevels
            join t  in db.Tiers      on tl.SaveId equals t.SaveId
            where ids.Contains(tl.GdLevelId) && t.Category == "main"
            select new { tl.GdLevelId, TierName = t.Name }
        ).ToDictionaryAsync(x => x.GdLevelId, x => x.TierName);

        var tagsByLevel = (await db.LevelTags
                .Where(t => ids.Contains(t.GdLevelId))
                .Select(t => new { t.GdLevelId, t.Tag })
                .ToListAsync())
            .GroupBy(x => x.GdLevelId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Tag).ToList() as IReadOnlyList<string>);

        var items = pageLevels.Select(l => new LevelSummary(
            l.GdLevelId, l.Name, l.Difficulty, l.AredlPosition, l.Source,
            mainTierByLevel.GetValueOrDefault(l.GdLevelId),
            l.ThumbnailUrl,
            tagsByLevel.GetValueOrDefault(l.GdLevelId, Array.Empty<string>())
        )).ToList();

        return Ok(new LevelsPage(page, perPage, total, items));
    }

    [HttpGet("{gdLevelId:long}")]
    public async Task<IActionResult> GetOne(long gdLevelId)
    {
        // Tracked entity so we can write back a freshly-derived thumbnail.
        var level = await db.Levels.FirstOrDefaultAsync(l => l.GdLevelId == gdLevelId);
        if (level is null) return NotFound();

        var ratings = await db.LevelSkillRatings.AsNoTracking()
            .Where(r => r.GdLevelId == gdLevelId)
            .ToDictionaryAsync(r => r.Skill, r => r.Rating);

        var tags = await db.LevelTags.AsNoTracking()
            .Where(t => t.GdLevelId == gdLevelId)
            .Select(t => t.Tag)
            .ToListAsync();

        var tier = await (
            from tl in db.TierLevels
            join t in db.Tiers on tl.SaveId equals t.SaveId
            where tl.GdLevelId == gdLevelId && t.Category == "main"
            select t.Name
        ).FirstOrDefaultAsync();

        // Best-effort side-fetch of AREDL verification videos. Only for levels
        // that AREDL knows about, and the call has its own short timeout.
        var verifications = new List<object>();
        if (level.AredlPosition is not null)
        {
            var rows = await aredl.GetVerificationsAsync(level.GdLevelId);
            verifications = rows.Select(v => (object)new
            {
                v.VideoUrl,
                Submitter = v.SubmittedBy?.GlobalName ?? v.SubmittedBy?.Username,
                v.AchievedAt,
            }).ToList();

            // Lazily cache a thumbnail from the first verification with a
            // recognizable YouTube URL. Saves a round-trip next time.
            if (level.ThumbnailUrl is null)
            {
                foreach (var v in rows)
                {
                    var id = AredlClient.ExtractYouTubeId(v.VideoUrl);
                    if (id is null) continue;
                    level.ThumbnailUrl = AredlClient.ThumbnailFor(id);
                    await db.SaveChangesAsync();
                    break;
                }
            }
        }

        return Ok(new
        {
            level.GdLevelId,
            level.Name,
            level.Difficulty,
            level.AredlPosition,
            level.AredlPoints,
            level.Source,
            Tier = tier,
            level.ThumbnailUrl,
            Skills = ratings,
            Tags = tags,
            Verifications = verifications,
        });
    }
}
