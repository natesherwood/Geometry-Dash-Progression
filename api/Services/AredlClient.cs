using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace GdCoach.Api.Services;

// Typed HttpClient for the public AREDL API. Used to side-fetch verification
// video links when a user opens a level detail. We don't seed these into our
// DB because AREDL allows submissions/edits and we'd rather always show the
// canonical current set.
public class AredlClient(HttpClient http, ILogger<AredlClient> log)
{
    public record Verification(string Id, string VideoUrl, bool HideVideo, Submitter? SubmittedBy, DateTime AchievedAt);
    public record Submitter(string Id, string Username, string? GlobalName);
    public record ResolvedLevel(string Id, string Name, int Position, long LevelId, List<Verification>? Verifications);

    public async Task<List<Verification>> GetVerificationsAsync(long gdLevelId, CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            // AREDL accepts the GD level id directly as the {level_id} path segment.
            var lvl = await http.GetFromJsonAsync<ResolvedLevel>(
                $"/v2/api/aredl/levels/{gdLevelId}",
                opts(),
                cts.Token);
            var rows = lvl?.Verifications ?? new();
            return rows.Where(v => !v.HideVideo && !string.IsNullOrWhiteSpace(v.VideoUrl)).ToList();
        }
        catch (Exception ex)
        {
            // Best-effort: AREDL being slow or down should not break our level detail endpoint.
            log.LogWarning(ex, "aredl detail fetch failed for gd_level_id={Id}", gdLevelId);
            return new();
        }
    }

    private static System.Text.Json.JsonSerializerOptions opts() => new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly Regex YouTubeId = new(
        @"(?:v=|youtu\.be/|/shorts/|/embed/)([A-Za-z0-9_-]{11})",
        RegexOptions.Compiled);

    // Returns the YouTube video id embedded in a watch / youtu.be / shorts URL,
    // or null if it doesn't match the expected pattern.
    public static string? ExtractYouTubeId(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var m = YouTubeId.Match(url);
        return m.Success ? m.Groups[1].Value : null;
    }

    // mqdefault is 320x180 — small enough for list rows, big enough for cards.
    public static string ThumbnailFor(string videoId) =>
        $"https://i.ytimg.com/vi/{videoId}/mqdefault.jpg";
}
