namespace SampleTwitter.API.Results;

public record MessageDeletedNotification(
    long ConversationId,
    long MessageId,
    long SenderId,
    long RecipientId,
    bool WasUnread,
    MessageResult? NewLastMessage);