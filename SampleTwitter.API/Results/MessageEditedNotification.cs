namespace SampleTwitter.API.Results;

public record MessageEditedNotification(
    long Id,
    long ConversationId,
    long SenderId,
    string SenderUsername,
    long RecipientId,
    string Text,
    DateTimeOffset SentAt,
    DateTimeOffset? ReadAt,
    DateTimeOffset EditedAt);