namespace SampleTwitter.API.Results;

public record NotificationResult(
    long Id,
    long RecipientId,
    string Type,
    NotificationActorResult Actor,
    NotificationPostSnippetResult TargetPost,
    NotificationPostSnippetResult? SourcePost,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);