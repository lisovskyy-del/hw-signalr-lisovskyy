using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SignalRTask.Data;
using SignalRTask.Hubs;
using SignalRTask.Models;
using SignalRTask.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")
        ?? "Data Source=webchat.db"));

builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddSingleton<PresenceTracker>();
builder.Services.AddSignalR();

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is missing.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwtSection["Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;

                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hub/chat"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/api/auth/register", async (
    AuthRequest req,
    AppDbContext db,
    IPasswordHasher<AppUser> hasher,
    TokenService tokens) =>
{
    var username = req.Username?.Trim() ?? string.Empty;
    if (username.Length < 2 || string.IsNullOrEmpty(req.Password) || req.Password.Length < 4)
    {
        return Results.BadRequest(new { error = "Вкажіть логін (від 2 символів) та пароль (від 4 символів)." });
    }

    var exists = await db.Users.AnyAsync(u => u.Username.ToLower() == username.ToLower());
    if (exists)
    {
        return Results.Conflict(new { error = "Користувач з таким ім'ям уже існує." });
    }

    var user = new AppUser
    {
        Username = username,
        CreatedAt = DateTimeOffset.UtcNow
    };
    user.PasswordHash = hasher.HashPassword(user, req.Password);

    db.Users.Add(user);
    await db.SaveChangesAsync();

    var token = tokens.CreateAccessToken(user);
    return Results.Created($"/api/users/{user.Id}", new AuthResponse(
        token,
        new UserSummaryDto(user.Id, user.Username, Online: false)
    ));
});

app.MapPost("/api/auth/login", async (
    AuthRequest req,
    AppDbContext db,
    IPasswordHasher<AppUser> hasher,
    TokenService tokens) =>
{
    var username = req.Username?.Trim() ?? string.Empty;
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == username.ToLower());

    if (user is null)
        return Results.Unauthorized();

    var result = hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password ?? string.Empty);
    if (result == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    var token = tokens.CreateAccessToken(user);
    return Results.Ok(new AuthResponse(
        token,
        new UserSummaryDto(user.Id, user.Username, Online: false)
    ));
});

app.MapGet("/api/users", async (AppDbContext db, PresenceTracker presence) =>
{
    var users = await db.Users
        .AsNoTracking()
        .OrderBy(u => u.Username)
        .Select(u => new { u.Id, u.Username })
        .ToListAsync();

    var result = users
        .Select(u => new UserSummaryDto(u.Id, u.Username, presence.IsOnline(u.Id)))
        .ToList();

    return Results.Ok(result);
}).RequireAuthorization();

app.MapGet("/api/messages/private/{otherUserId:int}", async (
    int otherUserId,
    ClaimsPrincipal principal,
    AppDbContext db) =>
{
    var rawId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!int.TryParse(rawId, out var currentUserId))
        return Results.Unauthorized();

    var messages = await db.Messages
        .AsNoTracking()
        .Where(m => m.RoomName == null &&
            ((m.SenderUserId == currentUserId && m.RecipientUserId == otherUserId) ||
             (m.SenderUserId == otherUserId && m.RecipientUserId == currentUserId)))
        .OrderByDescending(m => m.Id)
        .Take(50)
        .ToListAsync();

    messages.Reverse();

    var dtos = messages.Select(m => new PrivateMessageDto(
        m.Id,
        m.SenderUserId,
        m.SenderUsername,
        m.RecipientUserId ?? 0,
        m.Text,
        m.CreatedAt
    ));

    return Results.Ok(dtos);
}).RequireAuthorization();

app.MapPost("/api/announce", async (
    AnnounceRequest req,
    IHubContext<ChatHub, IChatClient> hubContext) =>
{
    if (string.IsNullOrWhiteSpace(req.Text))
        return Results.BadRequest(new { error = "Текст оголошення не може бути порожнім." });

    var message = ChatMessage.CreateSystem($"[Оголошення] {req.Text.Trim()}", req.Room?.Trim());

    if (string.IsNullOrWhiteSpace(req.Room))
    {
        await hubContext.Clients.All.ReceiveMessage(message);
    }
    else
    {
        await hubContext.Clients.Group(req.Room.Trim()).ReceiveMessage(message);
    }

    return Results.Ok(new { status = "sent" });
}).RequireAuthorization();

app.MapHub<ChatHub>("/hub/chat");

app.Run();