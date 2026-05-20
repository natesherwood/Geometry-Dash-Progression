using GdCoach.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Services;

// Deterministic candidate generation per prompt §7c with VERIFICATION.md D5
// (reach threshold widened from rank>=150 to rank>=1000 given the AREDL list
// is 1436 long). Produces a 5-deep shortlist per slot. The LLM agent picks
// the final one and writes reasoning.
public class CandidateService(AppDbContext db, SkillProfileService profiles)
{
    private const int ShortlistSize       = 5;
    private const int AttemptGrindCutoff  = 70;   // %
    private const int DismissalLookbackDays = 30;
    private const int ReachAredlMinRank   = 1000;
    // AREDL = extreme demons; only meaningful as a "reach" for users near the
    // top of GDDP. Below Ruby (ord 9) the user's reach picks should stay GDDP.
    private const int ReachAredlTierGate  = 9;

    public record CandidateLevel(
        long GdLevelId, string Name, int? Difficulty,
        string? Tier, int? AredlPosition,
        IReadOnlyDictionary<string, int> Skills,
        double StrongScore, double WeakScore, double FinalScore);

    public record Shortlist(
        IReadOnlyList<CandidateLevel> Comfort,
        IReadOnlyList<CandidateLevel> Stretch,
        IReadOnlyList<CandidateLevel> Reach,
        SkillProfileService.SkillProfile Profile,
        SkillProfileService.TierStanding Standing);

    public async Task<Shortlist> BuildAsync(long userId)
    {
        var profile  = await profiles.GetProfileAsync(userId);
        var standing = await profiles.GetTierStandingAsync(userId);

        // Exclusion set: completed, grinding, recently dismissed.
        var excluded = await BuildExclusionsAsync(userId);

        // Pull the main-tier ladder so we can locate comfort/stretch/reach tiers.
        var ladder = await db.Tiers.AsNoTracking()
            .Where(t => t.Category == "main")
            .OrderBy(t => t.Ord)
            .Select(t => new { t.SaveId, t.Name, t.Ord })
            .ToListAsync();

        string? saveIdAt(int ord) =>
            (ord >= 0 && ord < ladder.Count) ? ladder[ord].SaveId : null;

        // Candidate pools: pull (level, ratings) for each tier we care about,
        // plus the AREDL reach pool. Pulling per-tier keeps the query small.
        var comfortPool = await PoolForTierAsync(saveIdAt(standing.CurrentTierOrd), excluded);
        var stretchPool = await PoolForTierAsync(saveIdAt(standing.CurrentTierOrd + 1), excluded);
        var reachPoolGddp  = await PoolForTierAsync(saveIdAt(standing.CurrentTierOrd + 2), excluded);
        var reachPoolAredl = standing.CurrentTierOrd >= ReachAredlTierGate
            ? await PoolForAredlAsync(excluded)
            : new List<RawCandidate>();

        // Score each pool. The actual scoring rules per slot:
        // - Comfort:  rank by S_strong only.
        // - Stretch:  require >=1 top3 skill present AND >=1 bot3 skill present;
        //             rank by S_strong + 1.5 * S_weak.
        // - Reach:    require dominant skill not in bottom-1;
        //             rank by S_strong + 0.5 * S_weak.
        var comfort = comfortPool
            .Select(c => Score(c, profile))
            .OrderByDescending(c => c.StrongScore)
            .Take(ShortlistSize)
            .Select(c => c with { FinalScore = c.StrongScore })
            .ToList();

        var stretch = stretchPool
            .Select(c => Score(c, profile))
            .Where(c =>
                profile.StrongSkills.Any(s => c.Skills.GetValueOrDefault(s, 0) > 0) &&
                profile.WeakSkills  .Any(s => c.Skills.GetValueOrDefault(s, 0) > 0))
            .Select(c => c with { FinalScore = c.StrongScore + 1.5 * c.WeakScore })
            .OrderByDescending(c => c.FinalScore)
            .Take(ShortlistSize)
            .ToList();

        var bottomSkill = profile.WeakSkills.Count > 0 ? profile.WeakSkills[0] : null;
        var reach = reachPoolGddp.Concat(reachPoolAredl)
            .Select(c => Score(c, profile))
            .Where(c => bottomSkill is null || Dominant(c.Skills) != bottomSkill)
            .Select(c => c with { FinalScore = c.StrongScore + 0.5 * c.WeakScore })
            .OrderByDescending(c => c.FinalScore)
            .Take(ShortlistSize)
            .ToList();

        return new Shortlist(comfort, stretch, reach, profile, standing);
    }

    // ---- helpers -----------------------------------------------------------

    private async Task<HashSet<long>> BuildExclusionsAsync(long userId)
    {
        var completed = await db.Completions.AsNoTracking()
            .Where(c => c.UserId == userId)
            .Select(c => c.GdLevelId).ToListAsync();

        var grinding = await db.Attempts.AsNoTracking()
            .Where(a => a.UserId == userId && a.BestPercent >= AttemptGrindCutoff)
            .Select(a => a.GdLevelId).ToListAsync();

        var cutoff = DateTime.UtcNow.AddDays(-DismissalLookbackDays);
        var dismissed = await db.Recommendations.AsNoTracking()
            .Where(r => r.UserId == userId && r.Dismissed && r.GeneratedAt >= cutoff)
            .Select(r => r.GdLevelId).ToListAsync();

        return completed.Concat(grinding).Concat(dismissed).ToHashSet();
    }

    private record RawCandidate(
        long GdLevelId, string Name, int? Difficulty,
        string? Tier, int? AredlPosition,
        Dictionary<string, int> Skills);

    private async Task<List<RawCandidate>> PoolForTierAsync(string? saveId, HashSet<long> excluded)
    {
        if (saveId is null) return new();

        var rows = await (
            from tl in db.TierLevels
            where tl.SaveId == saveId
            join l in db.Levels on tl.GdLevelId equals l.GdLevelId
            join t in db.Tiers on tl.SaveId equals t.SaveId
            select new { l.GdLevelId, l.Name, l.Difficulty, Tier = t.Name, l.AredlPosition }
        ).ToListAsync();

        var ids = rows.Where(r => !excluded.Contains(r.GdLevelId)).Select(r => r.GdLevelId).ToList();
        if (ids.Count == 0) return new();

        var ratings = await db.LevelSkillRatings.AsNoTracking()
            .Where(r => ids.Contains(r.GdLevelId))
            .ToListAsync();

        var ratingsByLevel = ratings.GroupBy(r => r.GdLevelId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Skill, x => x.Rating));

        return rows
            .Where(r => ids.Contains(r.GdLevelId))
            .Select(r => new RawCandidate(
                r.GdLevelId, r.Name, r.Difficulty, r.Tier, r.AredlPosition,
                ratingsByLevel.GetValueOrDefault(r.GdLevelId, new())))
            .ToList();
    }

    private async Task<List<RawCandidate>> PoolForAredlAsync(HashSet<long> excluded)
    {
        var rows = await db.Levels.AsNoTracking()
            .Where(l => l.AredlPosition != null && l.AredlPosition >= ReachAredlMinRank)
            .Select(l => new { l.GdLevelId, l.Name, l.Difficulty, l.AredlPosition })
            .ToListAsync();

        var ids = rows.Where(r => !excluded.Contains(r.GdLevelId)).Select(r => r.GdLevelId).ToList();
        if (ids.Count == 0) return new();

        var ratings = await db.LevelSkillRatings.AsNoTracking()
            .Where(r => ids.Contains(r.GdLevelId))
            .ToListAsync();

        var ratingsByLevel = ratings.GroupBy(r => r.GdLevelId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Skill, x => x.Rating));

        return rows
            .Where(r => ids.Contains(r.GdLevelId))
            .Select(r => new RawCandidate(
                r.GdLevelId, r.Name, r.Difficulty, Tier: null, r.AredlPosition,
                ratingsByLevel.GetValueOrDefault(r.GdLevelId, new())))
            .ToList();
    }

    private static CandidateLevel Score(RawCandidate c, SkillProfileService.SkillProfile p)
    {
        double strong = 0, weak = 0;
        foreach (var s in p.StrongSkills) strong += c.Skills.GetValueOrDefault(s, 0) * p.Normalized[s];
        foreach (var s in p.WeakSkills)   weak   += c.Skills.GetValueOrDefault(s, 0) * (100 - p.Normalized[s]);
        return new CandidateLevel(c.GdLevelId, c.Name, c.Difficulty, c.Tier, c.AredlPosition,
                                  c.Skills, strong, weak, 0);
    }

    private static string? Dominant(IReadOnlyDictionary<string, int> ratings)
        => ratings.Where(kv => kv.Value > 0)
                  .OrderByDescending(kv => kv.Value)
                  .Select(kv => kv.Key)
                  .FirstOrDefault();
}
