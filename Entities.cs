namespace PushNotificationsApi;

public sealed class User
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public List<PushSubscriptionEntity> Subscriptions { get; set; } = [];
}

public sealed class PushSubscriptionEntity
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;
    public User? User { get; set; }
}