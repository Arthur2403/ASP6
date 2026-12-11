using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WebPush;

namespace PushNotificationsApi;

public sealed class PushSendReport
{
    public int SentCount { get; set; }
    public int RemovedExpiredCount { get; set; }
    public int FailedCount { get; set; }
}

public sealed class PushNotificationService
{
    private readonly AppDbContext _dbContext;
    private readonly VapidDetails _vapidDetails;
    private readonly ILogger<PushNotificationService> _logger;

    public PushNotificationService(
        AppDbContext dbContext,
        IConfiguration configuration,
        ILogger<PushNotificationService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;

        var subject = configuration["Vapid:Subject"];
        var publicKey = configuration["Vapid:PublicKey"];
        var privateKey = configuration["Vapid:PrivateKey"];

        if (string.IsNullOrWhiteSpace(subject) ||
            string.IsNullOrWhiteSpace(publicKey) ||
            string.IsNullOrWhiteSpace(privateKey) ||
            publicKey.StartsWith("REPLACE_WITH", StringComparison.Ordinal))
        {
            var generated = VapidHelper.GenerateVapidKeys();
            publicKey = generated.PublicKey;
            privateKey = generated.PrivateKey;
            subject ??= "mailto:admin@example.com";
            _logger.LogWarning(
                "VAPID keys were not configured; generated temporary keys for this run. PublicKey: {PublicKey}",
                publicKey);
        }

        PublicKey = publicKey;
        _vapidDetails = new VapidDetails(subject, publicKey, privateKey);
    }

    public string PublicKey { get; }

    public async Task<PushSubscriptionEntity> SaveSubscriptionAsync(
        SubscribePushRequest request,
        CancellationToken ct = default)
    {
        var existing = await _dbContext.PushSubscriptions
            .FirstOrDefaultAsync(
                s => s.UserId == request.UserId && s.Endpoint == request.Endpoint,
                ct);

        if (existing is not null)
        {
            existing.P256dh = request.Keys.P256dh;
            existing.Auth = request.Keys.Auth;
            await _dbContext.SaveChangesAsync(ct);
            _logger.LogInformation("Updated push subscription {SubscriptionId} for user {UserId}", existing.Id, request.UserId);
            return existing;
        }

        var entity = new PushSubscriptionEntity
        {
            UserId = request.UserId,
            Endpoint = request.Endpoint,
            P256dh = request.Keys.P256dh,
            Auth = request.Keys.Auth
        };

        _dbContext.PushSubscriptions.Add(entity);
        await _dbContext.SaveChangesAsync(ct);
        _logger.LogInformation("Created push subscription {SubscriptionId} for user {UserId}", entity.Id, request.UserId);
        return entity;
    }

    public async Task<PushSendReport> SendToUserAsync(
        int userId,
        string title,
        string body,
        CancellationToken ct = default)
    {
        var subscriptions = await _dbContext.PushSubscriptions
            .Where(s => s.UserId == userId)
            .ToListAsync(ct);

        return await DeliverToSubscriptionsAsync(subscriptions, title, body, ct);
    }

    public async Task<PushSendReport> BroadcastAsync(
        string title,
        string body,
        CancellationToken ct = default)
    {
        var subscriptions = await _dbContext.PushSubscriptions
            .ToListAsync(ct);

        return await DeliverToSubscriptionsAsync(subscriptions, title, body, ct);
    }

    private async Task<PushSendReport> DeliverToSubscriptionsAsync(
        List<PushSubscriptionEntity> subscriptions,
        string title,
        string body,
        CancellationToken ct)
    {
        var report = new PushSendReport();
        if (subscriptions.Count == 0)
        {
            return report;
        }

        var payload = JsonSerializer.Serialize(new { title, body });
        var client = new WebPushClient();
        var toRemove = new List<PushSubscriptionEntity>();

        foreach (var sub in subscriptions)
        {
            ct.ThrowIfCancellationRequested();

            var webPushSub = new PushSubscription(sub.Endpoint, sub.P256dh, sub.Auth);

            try
            {
                await client.SendNotificationAsync(webPushSub, payload, _vapidDetails);
                report.SentCount++;
            }
            catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                _logger.LogWarning(
                    "Push subscription {SubscriptionId} expired or is no longer valid (status {StatusCode}). Scheduling removal.",
                    sub.Id,
                    ex.StatusCode);
                toRemove.Add(sub);
                report.RemovedExpiredCount++;
            }
            catch (WebPushException ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to send push notification to subscription {SubscriptionId} (status {StatusCode})",
                    sub.Id,
                    ex.StatusCode);
                report.FailedCount++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error sending push to subscription {SubscriptionId}", sub.Id);
                report.FailedCount++;
            }
        }

        if (toRemove.Count > 0)
        {
            _dbContext.PushSubscriptions.RemoveRange(toRemove);
            await _dbContext.SaveChangesAsync(ct);
        }

        return report;
    }
}