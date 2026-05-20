namespace GdCoach.Api.Data.Entities;

public class User
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string? GdUsername { get; set; }
    public string? DiscordId { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<Completion> Completions { get; set; } = new();
    public List<Attempt> Attempts { get; set; } = new();
}

public class Completion
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long GdLevelId { get; set; }
    public DateTime CompletedAt { get; set; }
    public string Source { get; set; } = "self";  // 'self' | 'import'

    public User? User { get; set; }
    public Level? Level { get; set; }
}

public class Attempt
{
    public long UserId { get; set; }
    public long GdLevelId { get; set; }
    public int BestPercent { get; set; }
    public int AttemptCount { get; set; }
    public DateTime LastTriedAt { get; set; }

    public User? User { get; set; }
    public Level? Level { get; set; }
}

public enum RecSlot { Comfort, Stretch, Reach }
public enum RecConfidence { Plausible, Stretch, Aspirational }

public class Recommendation
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long GdLevelId { get; set; }
    public RecSlot Slot { get; set; }
    public RecConfidence Confidence { get; set; }
    public string? Reasoning { get; set; }
    public DateTime GeneratedAt { get; set; }
    public bool Dismissed { get; set; }
    public bool ActedOn { get; set; }

    public User? User { get; set; }
    public Level? Level { get; set; }
}

public class SkillSnapshot
{
    public long UserId { get; set; }
    public DateOnly SnapshotDate { get; set; }
    public string Skill { get; set; } = "";
    public decimal Score { get; set; }
}

public class LlmCall
{
    public long Id { get; set; }
    public long? UserId { get; set; }
    public string Purpose { get; set; } = "";
    public string Model { get; set; } = "";
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public int? LatencyMs { get; set; }
    public string? RequestSummary { get; set; }
    public string? ResponseSummary { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; }
}
