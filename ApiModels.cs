namespace PushNotificationsApi;

public sealed record CreateUserRequest(string Name, string Email);

public sealed record PushKeysDto(string P256dh, string Auth);

public sealed record SubscribePushRequest(int UserId, string Endpoint, PushKeysDto Keys);

public sealed record SendPushRequest(string Title, string Body);