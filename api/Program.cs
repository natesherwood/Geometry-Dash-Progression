using System.Text;
using System.Text.Json.Serialization;
using GdCoach.Api.Auth;
using GdCoach.Api.Data;
using GdCoach.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// ---- config ----------------------------------------------------------------
// DATABASE_URL accepts both postgresql://user:pass@host:port/db and the EF/Npgsql
// "Host=...;Username=...;..." form. Default points at the Postgres set up in
// step 1 of the build.
var dbUrl = Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? "postgresql://postgres:postgres@localhost:5432/gdcoach";
var connStr = BuildConnString(dbUrl);

var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET")
                ?? throw new InvalidOperationException("JWT_SECRET env var is required.");
var jwtSettings = new JwtSettings { Secret = jwtSecret };

// ---- services --------------------------------------------------------------
builder.Services.AddSingleton(jwtSettings);
builder.Services.AddSingleton<JwtTokenService>();

builder.Services.AddDbContext<AppDbContext>(opt => opt.UseNpgsql(connStr));

builder.Services.AddScoped<SkillProfileService>();
builder.Services.AddScoped<CandidateService>();
builder.Services.AddScoped<RecommendationOrchestrator>();

var aiBase = Environment.GetEnvironmentVariable("AI_SERVICE_URL") ?? "http://localhost:8001";
builder.Services.AddHttpClient<RecommendationClient>(c =>
{
    c.BaseAddress = new Uri(aiBase);
    c.Timeout     = TimeSpan.FromSeconds(45);
});

builder.Services.AddHttpClient<AredlClient>(c =>
{
    c.BaseAddress = new Uri("https://api.aredl.net");
    c.Timeout     = TimeSpan.FromSeconds(8);
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer           = true,
        ValidateAudience         = true,
        ValidateLifetime         = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer              = jwtSettings.Issuer,
        ValidAudience            = jwtSettings.Audience,
        IssuerSigningKey         = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret)),
        ClockSkew                = TimeSpan.FromMinutes(1),
    });
builder.Services.AddAuthorization();

builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins("http://localhost:5173").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(namingPolicy: System.Text.Json.JsonNamingPolicy.CamelCase)));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();


// Accepts both URL-style and key=value Postgres connection strings.
static string BuildConnString(string raw)
{
    if (!raw.StartsWith("postgres://") && !raw.StartsWith("postgresql://"))
        return raw;

    var u = new Uri(raw);
    var userInfo = u.UserInfo.Split(':', 2);
    var user = Uri.UnescapeDataString(userInfo[0]);
    var pass = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "";
    var db   = u.AbsolutePath.TrimStart('/');
    return $"Host={u.Host};Port={(u.Port > 0 ? u.Port : 5432)};Database={db};Username={user};Password={pass};Include Error Detail=true";
}
