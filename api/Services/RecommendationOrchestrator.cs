using GdCoach.Api.Data;
using GdCoach.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Services;

// Coordinates: build deterministic shortlist -> call AI -> persist recs.
// Cache rule (per prompt §7f): the "active set" is rows that are not
// dismissed, not acted_on, and generated within the last CacheWindowHours.
// Refresh hits the agent only when the active set is empty (or force=true).
public class RecommendationOrchestrator(
    AppDbContext db,
    CandidateService candidates,
    RecommendationClient aiClient,
    ILogger<RecommendationOrchestrator> log)
{
    private const int CacheWindowHours = 24;

    public record ActiveRow(
        long Id, RecSlot Slot, RecConfidence Confidence,
        long GdLevelId, string LevelName,
        int? AredlPosition, string? ThumbnailUrl,
        string Reasoning,
        DateTime GeneratedAt, bool FromCache);

    public async Task<IReadOnlyList<ActiveRow>> GetCurrentAsync(long userId)
    {
        var rows = await ActiveQuery(userId).ToListAsync();
        return rows.Select(r => new ActiveRow(
            r.Id, r.Slot, r.Confidence, r.GdLevelId,
            r.Level!.Name, r.Level.AredlPosition, r.Level.ThumbnailUrl,
            r.Reasoning ?? "", r.GeneratedAt, true)).ToList();
    }

    public async Task<IReadOnlyList<ActiveRow>> RefreshAsync(long userId, bool force)
    {
        if (!force)
        {
            var cached = await ActiveQuery(userId).ToListAsync();
            // A complete cached set has one row per slot. If all three present, reuse.
            var slots = cached.Select(r => r.Slot).Distinct().Count();
            if (slots == 3)
            {
                return cached.Select(r => new ActiveRow(
                    r.Id, r.Slot, r.Confidence, r.GdLevelId,
                    r.Level!.Name, r.Level.AredlPosition, r.Level.ThumbnailUrl,
                    r.Reasoning ?? "", r.GeneratedAt, true)).ToList();
            }
        }

        // Build shortlist using the deterministic recommender.
        var sl = await candidates.BuildAsync(userId);

        var req = new RecommendationClient.AiRequest(
            User: new RecommendationClient.AiUser(
                UserId:          userId,
                Tier:            sl.Standing.CurrentTierName,
                Profile:         sl.Profile.Normalized.ToDictionary(kv => kv.Key, kv => kv.Value),
                StrongSkills:    sl.Profile.StrongSkills,
                WeakSkills:      sl.Profile.WeakSkills,
                CompletionCount: sl.Profile.CompletionCount),
            Shortlists: new RecommendationClient.AiShortlists(
                Comfort: Map(sl.Comfort),
                Stretch: Map(sl.Stretch),
                Reach:   Map(sl.Reach)));

        RecommendationClient.AiResponse ai;
        try
        {
            ai = await aiClient.RecommendAsync(req);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "ai service call failed; degrading to deterministic top picks");
            ai = DegradeToTopPicks(sl);
        }

        // Invalidate any leftover active rows from older batches.
        var leftover = await ActiveQuery(userId).ToListAsync();
        foreach (var r in leftover) r.Dismissed = true;

        var batchTs = DateTime.UtcNow;
        var inserted = new List<Recommendation>();
        Insert(userId, batchTs, RecSlot.Comfort, sl.Comfort, ai.Comfort, inserted);
        Insert(userId, batchTs, RecSlot.Stretch, sl.Stretch, ai.Stretch, inserted);
        Insert(userId, batchTs, RecSlot.Reach,   sl.Reach,   ai.Reach,   inserted);

        await db.SaveChangesAsync();

        // Reload with Level navigation populated for the response.
        var ids = inserted.Select(r => r.Id).ToList();
        var hydrated = await db.Recommendations.AsNoTracking()
            .Include(r => r.Level)
            .Where(r => ids.Contains(r.Id))
            .ToListAsync();

        return hydrated.Select(r => new ActiveRow(
            r.Id, r.Slot, r.Confidence, r.GdLevelId,
            r.Level!.Name, r.Level.AredlPosition, r.Level.ThumbnailUrl,
            r.Reasoning ?? "", r.GeneratedAt, false)).ToList();
    }

    // Backfills missing thumbnails for AREDL levels in batches. Cheap-ish:
    // one AREDL detail call per level. Used by the dev-only admin endpoint.
    public async Task<int> BackfillThumbnailsAsync(int limit, AredlClient aredl, CancellationToken ct)
    {
        var todo = await db.Levels
            .Where(l => l.AredlPosition != null && l.ThumbnailUrl == null)
            .OrderBy(l => l.AredlPosition)
            .Take(limit)
            .ToListAsync(ct);

        var updated = 0;
        foreach (var lvl in todo)
        {
            if (ct.IsCancellationRequested) break;
            var rows = await aredl.GetVerificationsAsync(lvl.GdLevelId, ct);
            foreach (var v in rows)
            {
                var id = AredlClient.ExtractYouTubeId(v.VideoUrl);
                if (id is null) continue;
                lvl.ThumbnailUrl = AredlClient.ThumbnailFor(id);
                updated++;
                break;
            }
        }
        await db.SaveChangesAsync(ct);
        return updated;
    }

    public async Task<bool> DismissAsync(long userId, long recId)
    {
        var rec = await db.Recommendations
            .FirstOrDefaultAsync(r => r.Id == recId && r.UserId == userId);
        if (rec is null) return false;
        rec.Dismissed = true;
        await db.SaveChangesAsync();
        return true;
    }

    // ---- helpers -----------------------------------------------------------

    private IQueryable<Recommendation> ActiveQuery(long userId)
    {
        var cutoff = DateTime.UtcNow.AddHours(-CacheWindowHours);
        return db.Recommendations
            .Include(r => r.Level)
            .Where(r => r.UserId == userId
                        && !r.Dismissed
                        && !r.ActedOn
                        && r.GeneratedAt >= cutoff)
            .OrderByDescending(r => r.GeneratedAt);
    }

    private static IReadOnlyList<RecommendationClient.AiCandidate> Map(
        IReadOnlyList<CandidateService.CandidateLevel> src) =>
        src.Select(c => new RecommendationClient.AiCandidate(
            c.GdLevelId, c.Name, c.Difficulty, c.Tier, c.AredlPosition,
            c.Skills, c.StrongScore, c.WeakScore, c.FinalScore)).ToList();

    private void Insert(
        long userId, DateTime ts, RecSlot slot,
        IReadOnlyList<CandidateService.CandidateLevel> shortlist,
        RecommendationClient.AiPick? pick,
        List<Recommendation> acc)
    {
        if (pick is null || shortlist.Count == 0) return;

        var rec = new Recommendation
        {
            UserId       = userId,
            GdLevelId    = pick.LevelId,
            Slot         = slot,
            Confidence   = ParseConfidence(pick.Confidence, slot),
            Reasoning    = pick.Reasoning,
            GeneratedAt  = ts,
            Dismissed    = false,
            ActedOn      = false,
        };
        db.Recommendations.Add(rec);
        acc.Add(rec);
    }

    private static RecConfidence ParseConfidence(string raw, RecSlot fallbackSlot) =>
        raw?.ToLowerInvariant() switch
        {
            "plausible"    => RecConfidence.Plausible,
            "stretch"      => RecConfidence.Stretch,
            "aspirational" => RecConfidence.Aspirational,
            _              => fallbackSlot switch
            {
                RecSlot.Comfort => RecConfidence.Plausible,
                RecSlot.Stretch => RecConfidence.Stretch,
                _               => RecConfidence.Aspirational,
            },
        };

    private static RecommendationClient.AiResponse DegradeToTopPicks(
        CandidateService.Shortlist sl)
    {
        RecommendationClient.AiPick? Top(IReadOnlyList<CandidateService.CandidateLevel> list, string conf)
            => list.Count == 0 ? null : new(
                list[0].GdLevelId, conf,
                "(auto-generated: agent unreachable, picked top deterministic candidate)");

        return new RecommendationClient.AiResponse(
            Comfort: Top(sl.Comfort, "plausible"),
            Stretch: Top(sl.Stretch, "stretch"),
            Reach:   Top(sl.Reach,   "aspirational"),
            LlmCallId: null, Stub: true);
    }
}
