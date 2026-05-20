using System.Security.Claims;

namespace GdCoach.Api.Auth;

public static class UserContext
{
    // JwtBearer maps "sub" → NameIdentifier by default. We issue sub = user id.
    public static long GetUserId(this ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? throw new UnauthorizedAccessException("missing user id claim");
        return long.Parse(raw);
    }
}
