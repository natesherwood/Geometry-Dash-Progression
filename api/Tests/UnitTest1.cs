using GdCoach.Api.Data;
using GdCoach.Api.Data.Entities;
using GdCoach.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Tests;

// Seeds a tiny universe in an InMemory DbContext and exercises the services
// that drive the recommender. Keeps the DB tests fast and isolated from
// Postgres so `dotnet test` runs anywhere.
public class RecommenderTests : IDisposable
{
    private readonly AppDbContext _db;

    public RecommenderTests()
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _db = new AppDbContext(opt);
        Seed();
    }

    public void Dispose() { _db.Dispose(); GC.SuppressFinalize(this); }

    private void Seed()
    {
        _db.Tiers.AddRange(
            new Tier { SaveId = "beginner", Name = "Beginner", Category = "main", Ord = 0, ReqLevels = 2 },
            new Tier { SaveId = "bronze",   Name = "Bronze",   Category = "main", Ord = 1, ReqLevels = 2 },
            new Tier { SaveId = "silver",   Name = "Silver",   Category = "main", Ord = 2, ReqLevels = 2 });

        _db.Levels.AddRange(
            new Level { GdLevelId = 1, Name = "B1",  Source = "gddp" },
            new Level { GdLevelId = 2, Name = "B2",  Source = "gddp" },
            new Level { GdLevelId = 3, Name = "B3",  Source = "gddp" },
            new Level { GdLevelId = 4, Name = "Br1", Source = "gddp" },
            new Level { GdLevelId = 5, Name = "Br2", Source = "gddp" },
            new Level { GdLevelId = 6, Name = "S1",  Source = "gddp" },
            new Level { GdLevelId = 7, Name = "S2",  Source = "gddp" });

        _db.TierLevels.AddRange(
            new TierLevel { SaveId = "beginner", GdLevelId = 1, Ord = 0 },
            new TierLevel { SaveId = "beginner", GdLevelId = 2, Ord = 1 },
            new TierLevel { SaveId = "beginner", GdLevelId = 3, Ord = 2 },
            new TierLevel { SaveId = "bronze",   GdLevelId = 4, Ord = 0 },
            new TierLevel { SaveId = "bronze",   GdLevelId = 5, Ord = 1 },
            new TierLevel { SaveId = "silver",   GdLevelId = 6, Ord = 0 },
            new TierLevel { SaveId = "silver",   GdLevelId = 7, Ord = 1 });

        // Every level rates 3 on `memory` and `timings`, 0 elsewhere. This
        // makes strong/weak predictions deterministic.
        foreach (var lid in new long[] { 1, 2, 3, 4, 5, 6, 7 })
        {
            foreach (var skill in SkillProfileService.Skills)
            {
                int r = skill is "memory" or "timings" ? 3 : 0;
                _db.LevelSkillRatings.Add(new LevelSkillRating
                    { GdLevelId = lid, Skill = skill, Rating = r });
            }
        }

        _db.Users.Add(new User { Id = 1, Email = "u@t", PasswordHash = "x", CreatedAt = DateTime.UtcNow });
        _db.SaveChanges();
    }

    private SkillProfileService Profiles()   => new(_db);
    private CandidateService    Candidates() => new(_db, Profiles());

    // ---- profile ------------------------------------------------------------

    [Fact]
    public async Task NewUserProfileIsAllZeros()
    {
        var p = await Profiles().GetProfileAsync(userId: 1);
        Assert.Equal(0, p.CompletionCount);
        Assert.All(p.Raw.Values, v => Assert.Equal(0, v));
    }

    [Fact]
    public async Task ProfileSumsRatingsAcrossCompletions()
    {
        _db.Completions.AddRange(
            new Completion { UserId = 1, GdLevelId = 1, CompletedAt = DateTime.UtcNow },
            new Completion { UserId = 1, GdLevelId = 2, CompletedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var p = await Profiles().GetProfileAsync(userId: 1);
        Assert.Equal(2, p.CompletionCount);
        Assert.Equal(6, p.Raw["memory"]);   // 3 per level × 2 levels
        Assert.Equal(6, p.Raw["timings"]);
        Assert.Equal(0, p.Raw["ship"]);
        Assert.Contains("memory",  p.StrongSkills);
        Assert.Contains("timings", p.StrongSkills);
    }

    // ---- tier walk ----------------------------------------------------------

    [Fact]
    public async Task TierIsBeginnerForNewUser()
    {
        var t = await Profiles().GetTierStandingAsync(userId: 1);
        Assert.Equal("beginner", t.CurrentTierSaveId);
        Assert.Equal(0, t.CurrentTierOrd);
        Assert.Equal("bronze", t.NextTierSaveId);
    }

    [Fact]
    public async Task TierAdvancesAfterReqLevelsCompletions()
    {
        // Beginner.ReqLevels = 2.
        _db.Completions.AddRange(
            new Completion { UserId = 1, GdLevelId = 1, CompletedAt = DateTime.UtcNow },
            new Completion { UserId = 1, GdLevelId = 2, CompletedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var t = await Profiles().GetTierStandingAsync(userId: 1);
        Assert.Equal("bronze", t.CurrentTierSaveId);
    }

    // ---- candidate generation -----------------------------------------------

    [Fact]
    public async Task ShortlistExcludesCompletedLevels()
    {
        _db.Completions.AddRange(
            new Completion { UserId = 1, GdLevelId = 1, CompletedAt = DateTime.UtcNow },
            new Completion { UserId = 1, GdLevelId = 2, CompletedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var sl = await Candidates().BuildAsync(userId: 1);
        // User just advanced to Bronze; comfort should be Bronze levels, not beginner.
        Assert.DoesNotContain(sl.Comfort, c => c.GdLevelId == 1 || c.GdLevelId == 2);
        Assert.All(sl.Comfort, c => Assert.Equal("Bronze", c.Tier));
    }

    [Fact]
    public async Task ShortlistExcludesGrindingAttempts()
    {
        // User is grinding level 2 at best 80% — should be excluded.
        _db.Attempts.Add(new Attempt
            { UserId = 1, GdLevelId = 2, BestPercent = 80, AttemptCount = 5, LastTriedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var sl = await Candidates().BuildAsync(userId: 1);
        Assert.DoesNotContain(sl.Comfort, c => c.GdLevelId == 2);
    }
}
