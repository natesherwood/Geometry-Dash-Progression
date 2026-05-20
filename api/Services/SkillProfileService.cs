using GdCoach.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Services;

// Computes a user's skill profile and current tier from their completions.
//
// Diverges from prompt §7a/§7b in line with _research/VERIFICATION.md D1a + D2:
//   * skill profile sums per-skill ratings directly (no level-XP multiplier)
//   * tier progression = consecutive tiers cleared by completion count
public class SkillProfileService(AppDbContext db)
{
    // 10 numeric skill axes — locked to match level_skill_ratings.skill values
    public static readonly IReadOnlyList<string> Skills = new[]
    {
        "chokepoints", "duals", "fastPaced", "cps", "memory",
        "nerve",       "ship",  "swing",     "timings", "wave",
    };

    public record SkillProfile(
        IReadOnlyDictionary<string, double> Raw,        // raw sums (0..N×3)
        IReadOnlyDictionary<string, double> Normalized, // min-max normalized 0..100
        IReadOnlyList<string> StrongSkills,             // top 3
        IReadOnlyList<string> WeakSkills,               // bottom 3
        int CompletionCount);

    public record TierStanding(
        string? CurrentTierSaveId,
        string? CurrentTierName,
        int CurrentTierOrd,            // 0-based index into the main tier list
        string? NextTierSaveId,
        string? NextTierName,
        int CompletedInCurrent,
        int? ReqLevelsCurrent,
        int CompletedInNext,
        int? ReqLevelsNext);

    public async Task<SkillProfile> GetProfileAsync(long userId)
    {
        // Sum each skill rating across all completed levels in one round-trip.
        var raw = await (
            from c in db.Completions
            where c.UserId == userId
            join r in db.LevelSkillRatings on c.GdLevelId equals r.GdLevelId
            group r by r.Skill into g
            select new { Skill = g.Key, Sum = g.Sum(x => (double)x.Rating) }
        ).ToDictionaryAsync(x => x.Skill, x => x.Sum);

        // Ensure every axis is present (zero if the user has never touched it).
        var rawFull = Skills.ToDictionary(s => s, s => raw.GetValueOrDefault(s, 0));

        var completionCount = await db.Completions.CountAsync(c => c.UserId == userId);

        // Min-max normalize across the user's own profile so the radar uses the
        // full 0..100 range. eps protects against all-zero profiles (new users).
        var min = rawFull.Values.Min();
        var max = rawFull.Values.Max();
        var denom = max - min;
        var normalized = rawFull.ToDictionary(
            kv => kv.Key,
            kv => denom < 1e-9 ? 0.0 : 100.0 * (kv.Value - min) / denom);

        var ordered = normalized.OrderByDescending(kv => kv.Value).ToList();
        var strong = ordered.Take(3).Select(kv => kv.Key).ToList();
        var weak   = ordered.AsEnumerable().Reverse().Take(3).Select(kv => kv.Key).ToList();

        return new SkillProfile(rawFull, normalized, strong, weak, completionCount);
    }

    public async Task<TierStanding> GetTierStandingAsync(long userId)
    {
        // Pull the main tier ladder once.
        var ladder = await db.Tiers.AsNoTracking()
            .Where(t => t.Category == "main")
            .OrderBy(t => t.Ord)
            .Select(t => new { t.SaveId, t.Name, t.ReqLevels })
            .ToListAsync();

        // For each tier, count this user's completions of levels in that tier.
        var counts = (await (
            from c in db.Completions
            where c.UserId == userId
            join tl in db.TierLevels on c.GdLevelId equals tl.GdLevelId
            join t  in db.Tiers      on tl.SaveId   equals t.SaveId
            where t.Category == "main"
            group c by tl.SaveId into g
            select new { SaveId = g.Key, N = g.Count() }
        ).ToListAsync()).ToDictionary(x => x.SaveId, x => x.N);

        // Walk the ladder. Stop at the first tier the user has NOT yet cleared.
        int currentOrd = 0;
        for (var i = 0; i < ladder.Count; i++)
        {
            var t = ladder[i];
            var done = counts.GetValueOrDefault(t.SaveId, 0);
            if (done < (t.ReqLevels ?? int.MaxValue))
            {
                currentOrd = i;
                break;
            }
            currentOrd = i + 1;  // cleared this tier — next loop checks the one above
        }
        currentOrd = Math.Min(currentOrd, ladder.Count - 1);

        var cur  = ladder[currentOrd];
        var next = currentOrd + 1 < ladder.Count ? ladder[currentOrd + 1] : null;

        return new TierStanding(
            CurrentTierSaveId:  cur.SaveId,
            CurrentTierName:    cur.Name,
            CurrentTierOrd:     currentOrd,
            NextTierSaveId:     next?.SaveId,
            NextTierName:       next?.Name,
            CompletedInCurrent: counts.GetValueOrDefault(cur.SaveId, 0),
            ReqLevelsCurrent:   cur.ReqLevels,
            CompletedInNext:    next is null ? 0 : counts.GetValueOrDefault(next.SaveId, 0),
            ReqLevelsNext:      next?.ReqLevels);
    }
}
