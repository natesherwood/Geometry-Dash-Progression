using System.Net.Http.Json;
using System.Text.Json;

namespace GdCoach.Api.Services;

// Typed HttpClient for the FastAPI agent service. Serializes to camelCase
// (ASP.NET default) so the Pydantic models on the Python side accept it via
// their camelCase aliases.
public class RecommendationClient(HttpClient http)
{
    public record AiUser(
        long UserId, string? Tier,
        Dictionary<string, double> Profile,
        IReadOnlyList<string> StrongSkills,
        IReadOnlyList<string> WeakSkills,
        int CompletionCount);

    public record AiCandidate(
        long GdLevelId, string Name, int? Difficulty,
        string? Tier, int? AredlPosition,
        IReadOnlyDictionary<string, int> Skills,
        double StrongScore, double WeakScore, double FinalScore);

    public record AiShortlists(
        IReadOnlyList<AiCandidate> Comfort,
        IReadOnlyList<AiCandidate> Stretch,
        IReadOnlyList<AiCandidate> Reach);

    public record AiRequest(AiUser User, AiShortlists Shortlists);

    public record AiPick(long LevelId, string Confidence, string Reasoning);

    public record AiResponse(
        AiPick? Comfort, AiPick? Stretch, AiPick? Reach,
        long? LlmCallId, bool Stub);

    public async Task<AiResponse> RecommendAsync(AiRequest req, CancellationToken ct = default)
    {
        var resp = await http.PostAsJsonAsync("/agent/recommend", req, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<AiResponse>(cancellationToken: ct);
        return body ?? throw new InvalidOperationException("empty agent response");
    }
}
