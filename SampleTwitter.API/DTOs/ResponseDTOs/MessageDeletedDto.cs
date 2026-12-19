namespace SampleTwitter.API.DTOs.ResponseDTOs;

public record MessageDeletedDto(
    long ConversationId,
    long MessageId,
    long SenderId,
    bool WasUnread,
    MessageResponse? NewLastMessage);