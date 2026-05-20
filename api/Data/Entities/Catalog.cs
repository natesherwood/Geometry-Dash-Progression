namespace GdCoach.Api.Data.Entities;

// Catalog tables (tiers, skillsets, levels, etc.) are seeded externally by
// scripts/seed_levels.py. The API treats them as read-only references.

public class Tier
{
    public string SaveId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";   // 'main' | 'legacy' | 'bonus' | 'monthly'
    public int Ord { get; set; }
    public int? ReqLevels { get; set; }
    public string? Description { get; set; }

    public List<TierLevel> TierLevels { get; set; } = new();
}

public class Skillset
{
    public string Key { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Type { get; set; } = "";        // 'none' | 'gamemode' | 'misc' | 'platformer' | 'special'
    public string? Description { get; set; }
    public string? Sprite { get; set; }
}

public class Level
{
    public long GdLevelId { get; set; }
    public string Name { get; set; } = "";
    public int? Difficulty { get; set; }          // 0..15
    public int? AredlPosition { get; set; }
    public int? AredlPoints { get; set; }
    public bool AredlLegacy { get; set; }
    public string Source { get; set; } = "";      // 'gddp' | 'aredl' | 'both'
    public string? ThumbnailUrl { get; set; }     // YouTube thumbnail derived from AREDL verification
    public DateTime UpdatedAt { get; set; }

    public List<LevelSkillRating> SkillRatings { get; set; } = new();
    public List<LevelTag> Tags { get; set; } = new();
    public List<TierLevel> TierLevels { get; set; } = new();
}

public class TierLevel
{
    public string SaveId { get; set; } = "";
    public long GdLevelId { get; set; }
    public int Ord { get; set; }

    public Tier? Tier { get; set; }
    public Level? Level { get; set; }
}

public class LevelSkillRating
{
    public long GdLevelId { get; set; }
    public string Skill { get; set; } = "";       // one of the 10 fixed skill keys
    public int Rating { get; set; }               // 0..3

    public Level? Level { get; set; }
}

public class LevelTag
{
    public long GdLevelId { get; set; }
    public string Tag { get; set; } = "";

    public Level? Level { get; set; }
    public Skillset? Skillset { get; set; }
}
