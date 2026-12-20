namespace SampleTwitter.API.DTOs.ResponseDTOs;

public record NotificationResponse(
    long Id,
    string Type,
    NotificationActorDto Actor,
    NotificationPostSnippetDto TargetPost,
    NotificationPostSnippetDto? SourcePost,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);