namespace SampleTwitter.API.Results;

public record NotificationRemovedResult(long NotificationId, long RecipientId, bool WasUnread);