namespace SampleTwitter.API.Results;

public record NotificationsReadResult(long RecipientId, long? NotificationId, DateTimeOffset ReadAt);