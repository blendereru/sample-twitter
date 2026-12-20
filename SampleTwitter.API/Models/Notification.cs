namespace SampleTwitter.API.Models;

public class Notification
{
    public long Id { get; private set; }
    public long RecipientId { get; private set; }
    public User Recipient { get; private set; } = null!;
    public long ActorId { get; private set; }
    public User Actor { get; private set; } = null!;
    public NotificationType Type { get; private set; }
    public long TargetPostId { get; private set; }
    public Post TargetPost { get; private set; } = null!;
    public long? SourcePostId { get; private set; }
    public Post? SourcePost { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    /// <summary>
    /// Used by EF Core for materialization. Application code must use <see cref="Create"/>.
    /// </summary>
    private Notification()
    {
    }

    public static Notification Create(
        long recipientId,
        long actorId,
        NotificationType type,
        long targetPostId,
        long? sourcePostId = null,
        DateTimeOffset? now = null)
    {
        if (recipientId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(recipientId), "Recipient ID must be positive.");
        }

        if (actorId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(actorId), "Actor ID must be positive.");
        }

        if (recipientId == actorId)
        {
            throw new ArgumentException("A user cannot create a notification for themselves.", nameof(actorId));
        }

        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), "Unsupported notification type.");
        }

        if (targetPostId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetPostId), "Target post ID must be positive.");
        }

        if (type is NotificationType.Reply or NotificationType.Quote)
        {
            if (sourcePostId is null or <= 0)
            {
                throw new ArgumentException(
                    $"A positive {nameof(sourcePostId)} is required for {type} notifications.",
                    nameof(sourcePostId));
            }
        }
        else if (sourcePostId is not null)
        {
            throw new ArgumentException(
                $"{nameof(sourcePostId)} must be null for {type} notifications.",
                nameof(sourcePostId));
        }

        return new Notification
        {
            RecipientId = recipientId,
            ActorId = actorId,
            Type = type,
            TargetPostId = targetPostId,
            SourcePostId = sourcePostId,
            CreatedAt = now ?? DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// Marks the notification as read. Returns <see langword="false"/> if it was already read.
    /// </summary>
    public bool MarkRead(DateTimeOffset? now = null)
    {
        if (ReadAt.HasValue)
        {
            return false;
        }

        ReadAt = now ?? DateTimeOffset.UtcNow;
        return true;
    }
}