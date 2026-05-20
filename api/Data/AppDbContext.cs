using GdCoach.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace GdCoach.Api.Data;

// db/init.sql is the canonical schema. This DbContext maps to it for
// querying/inserting; we do not run EF migrations against this DB.
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Tier> Tiers => Set<Tier>();
    public DbSet<Skillset> Skillsets => Set<Skillset>();
    public DbSet<Level> Levels => Set<Level>();
    public DbSet<TierLevel> TierLevels => Set<TierLevel>();
    public DbSet<LevelSkillRating> LevelSkillRatings => Set<LevelSkillRating>();
    public DbSet<LevelTag> LevelTags => Set<LevelTag>();

    public DbSet<User> Users => Set<User>();
    public DbSet<Completion> Completions => Set<Completion>();
    public DbSet<Attempt> Attempts => Set<Attempt>();
    public DbSet<Recommendation> Recommendations => Set<Recommendation>();
    public DbSet<SkillSnapshot> SkillSnapshots => Set<SkillSnapshot>();
    public DbSet<LlmCall> LlmCalls => Set<LlmCall>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // ---- tiers ------------------------------------------------------
        b.Entity<Tier>(e =>
        {
            e.ToTable("tiers");
            e.HasKey(x => x.SaveId);
            e.Property(x => x.SaveId).HasColumnName("save_id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.Category).HasColumnName("category");
            e.Property(x => x.Ord).HasColumnName("ord");
            e.Property(x => x.ReqLevels).HasColumnName("req_levels");
            e.Property(x => x.Description).HasColumnName("description");
        });

        b.Entity<Skillset>(e =>
        {
            e.ToTable("skillsets");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasColumnName("key");
            e.Property(x => x.DisplayName).HasColumnName("display_name");
            e.Property(x => x.Type).HasColumnName("type");
            e.Property(x => x.Description).HasColumnName("description");
            e.Property(x => x.Sprite).HasColumnName("sprite");
        });

        b.Entity<Level>(e =>
        {
            e.ToTable("levels");
            e.HasKey(x => x.GdLevelId);
            e.Property(x => x.GdLevelId).HasColumnName("gd_level_id");
            e.Property(x => x.Name).HasColumnName("name");
            e.Property(x => x.Difficulty).HasColumnName("difficulty");
            e.Property(x => x.AredlPosition).HasColumnName("aredl_position");
            e.Property(x => x.AredlPoints).HasColumnName("aredl_points");
            e.Property(x => x.AredlLegacy).HasColumnName("aredl_legacy");
            e.Property(x => x.Source).HasColumnName("source");
            e.Property(x => x.ThumbnailUrl).HasColumnName("thumbnail_url");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        b.Entity<TierLevel>(e =>
        {
            e.ToTable("tier_levels");
            e.HasKey(x => new { x.SaveId, x.GdLevelId });
            e.Property(x => x.SaveId).HasColumnName("save_id");
            e.Property(x => x.GdLevelId).HasColumnName("gd_level_id");
            e.Property(x => x.Ord).HasColumnName("ord");
            e.HasOne(x => x.Tier).WithMany(t => t.TierLevels).HasForeignKey(x => x.SaveId);
            e.HasOne(x => x.Level).WithMany(l => l.TierLevels).HasForeignKey(x => x.GdLevelId);
        });

        b.Entity<LevelSkillRating>(e =>
        {
            e.ToTable("level_skill_ratings");
            e.HasKey(x => new { x.GdLevelId, x.Skill });
            e.Property(x => x.GdLevelId).HasColumnName("gd_level_id");
            e.Property(x => x.Skill).HasColumnName("skill");
            e.Property(x => x.Rating).HasColumnName("rating");
            e.HasOne(x => x.Level).WithMany(l => l.SkillRatings).HasForeignKey(x => x.GdLevelId);
        });

        b.Entity<LevelTag>(e =>
        {
            e.ToTable("level_tags");
            e.HasKey(x => new { x.GdLevelId, x.Tag });
            e.Property(x => x.GdLevelId).HasColumnName("gd_level_id");
            e.Property(x => x.Tag).HasColumnName("tag");
            e.HasOne(x => x.Level).WithMany(l => l.Tags).HasForeignKey(x => x.GdLevelId);
            e.HasOne(x => x.Skillset).WithMany().HasForeignKey(x => x.Tag);
        });

        // ---- users + tracking -------------------------------------------
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Email).HasColumnName("email");
            e.Property(x => x.PasswordHash).HasColumnName("password_hash");
            e.Property(x => x.GdUsername).HasColumnName("gd_username");
            e.Property(x => x.DiscordId).HasColumnName("discord_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        b.Entity<Completion>(e =>
        {
            e.ToTable("completions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.GdLevelId }).IsUnique();
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.GdLevelId).HasColumnName("gd_level_id");
            e.Property(x => x.CompletedAt).HasColumnName("completed_at");
            e.Property(x => x.Source).HasColumnName("source");
            e.HasOne(x => x.User).WithMany(u => u.Completions).HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Level).WithMany().HasForeignKey(x => x.GdLevelId);
        });

        b.Entity<Attempt>(e =>
        {
            e.ToTable("attempts");
            e.HasKey(x => new { x.UserId, x.GdLevelId });
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.GdLevelId).HasColumnName("gd_level_id");
            e.Property(x => x.BestPercent).HasColumnName("best_percent");
            e.Property(x => x.AttemptCount).HasColumnName("attempt_count");
            e.Property(x => x.LastTriedAt).HasColumnName("last_tried_at");
            e.HasOne(x => x.User).WithMany(u => u.Attempts).HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Level).WithMany().HasForeignKey(x => x.GdLevelId);
        });

        b.Entity<Recommendation>(e =>
        {
            e.ToTable("recommendations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.GdLevelId).HasColumnName("gd_level_id");
            e.Property(x => x.Slot)
                .HasColumnName("slot")
                .HasConversion(v => v.ToString().ToLower(), s => Enum.Parse<RecSlot>(s, true));
            e.Property(x => x.Confidence)
                .HasColumnName("confidence")
                .HasConversion(v => v.ToString().ToLower(), s => Enum.Parse<RecConfidence>(s, true));
            e.Property(x => x.Reasoning).HasColumnName("reasoning");
            e.Property(x => x.GeneratedAt).HasColumnName("generated_at");
            e.Property(x => x.Dismissed).HasColumnName("dismissed");
            e.Property(x => x.ActedOn).HasColumnName("acted_on");
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Level).WithMany().HasForeignKey(x => x.GdLevelId);
        });

        b.Entity<SkillSnapshot>(e =>
        {
            e.ToTable("skill_snapshots");
            e.HasKey(x => new { x.UserId, x.SnapshotDate, x.Skill });
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.SnapshotDate).HasColumnName("snapshot_date");
            e.Property(x => x.Skill).HasColumnName("skill");
            e.Property(x => x.Score).HasColumnName("score").HasColumnType("numeric(5,2)");
        });

        b.Entity<LlmCall>(e =>
        {
            e.ToTable("llm_calls");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.Purpose).HasColumnName("purpose");
            e.Property(x => x.Model).HasColumnName("model");
            e.Property(x => x.InputTokens).HasColumnName("input_tokens");
            e.Property(x => x.OutputTokens).HasColumnName("output_tokens");
            e.Property(x => x.LatencyMs).HasColumnName("latency_ms");
            e.Property(x => x.RequestSummary).HasColumnName("request_summary");
            e.Property(x => x.ResponseSummary).HasColumnName("response_summary");
            e.Property(x => x.Error).HasColumnName("error");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
    }
}
