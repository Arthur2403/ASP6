using Microsoft.EntityFrameworkCore;
using PushNotificationsApi;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=push_notifications.db";

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddScoped<PushNotificationService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.UseStaticFiles();

app.MapGet("/api/push/vapid-public-key", (PushNotificationService pushService) =>
{
    return Results.Ok(new { publicKey = pushService.PublicKey });
});

app.MapPost("/api/users", async (
    CreateUserRequest request,
    AppDbContext db,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    var name = request.Name?.Trim() ?? string.Empty;
    var email = request.Email?.Trim() ?? string.Empty;

    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
    {
        return Results.BadRequest(new { error = "Valid Name and Email are required." });
    }

    var exists = await db.Users.AnyAsync(u => u.Email.ToLower() == email.ToLower(), ct);
    if (exists)
    {
        return Results.Conflict(new { error = "User with this email already exists." });
    }

    var user = new User
    {
        Name = name,
        Email = email
    };

    db.Users.Add(user);
    await db.SaveChangesAsync(ct);

    logger.LogInformation("Registered user {UserId} ({Email})", user.Id, user.Email);
    return Results.Created($"/api/users/{user.Id}", new { user.Id, user.Name, user.Email });
});

app.MapPost("/api/push/subscribe", async (
    SubscribePushRequest request,
    AppDbContext db,
    PushNotificationService pushService,
    CancellationToken ct) =>
{
    if (request.UserId <= 0 ||
        string.IsNullOrWhiteSpace(request.Endpoint) ||
        string.IsNullOrWhiteSpace(request.Keys?.P256dh) ||
        string.IsNullOrWhiteSpace(request.Keys?.Auth))
    {
        return Results.BadRequest(new { error = "UserId, Endpoint, P256dh, and Auth are required." });
    }

    var userExists = await db.Users.AnyAsync(u => u.Id == request.UserId, ct);
    if (!userExists)
    {
        return Results.NotFound(new { error = $"User with id {request.UserId} not found." });
    }

    var saved = await pushService.SaveSubscriptionAsync(request, ct);
    return Results.Ok(new
    {
        saved.Id,
        saved.UserId,
        saved.Endpoint
    });
});

app.MapPost("/api/push/send/{userId:int}", async (
    int userId,
    SendPushRequest request,
    AppDbContext db,
    PushNotificationService pushService,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Body))
    {
        return Results.BadRequest(new { error = "Title and Body are required." });
    }

    var userExists = await db.Users.AnyAsync(u => u.Id == userId, ct);
    if (!userExists)
    {
        return Results.NotFound(new { error = $"User with id {userId} not found." });
    }

    var report = await pushService.SendToUserAsync(userId, request.Title.Trim(), request.Body.Trim(), ct);
    return Results.Ok(report);
});

app.MapPost("/api/push/broadcast", async (
    SendPushRequest request,
    PushNotificationService pushService,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Body))
    {
        return Results.BadRequest(new { error = "Title and Body are required." });
    }

    var report = await pushService.BroadcastAsync(request.Title.Trim(), request.Body.Trim(), ct);
    return Results.Ok(report);
});

app.Run();