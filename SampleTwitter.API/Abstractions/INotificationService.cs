using SampleTwitter.API.Results;

namespace SampleTwitter.API.Abstractions;

public interface INotificationService
{
    Task<IReadOnlyList<NotificationResult>> GetNotifications(
        long recipientId,
        long? before = null,
        long? after = null,
        int limit = 30,
        CancellationToken ct = default);

    Task<int> GetUnreadCount(long recipientId, CancellationToken ct = default);

    Task MarkAllAsRead(long recipientId, CancellationToken ct = default);

    Task MarkAsRead(long notificationId, long recipientId, CancellationToken ct = default);

    Task NotifyReply(long recipientId, long actorId, long targetPostId, long sourcePostId, CancellationToken ct = default);

    Task NotifyQuote(long recipientId, long actorId, long targetPostId, long sourcePostId, CancellationToken ct = default);

    Task NotifyRepost(long recipientId, long actorId, long targetPostId, CancellationToken ct = default);

    Task RemoveRepostNotification(long actorId, long targetPostId, CancellationToken ct = default);

    Task RemoveNotificationsForPost(long postId, CancellationToken ct = default);
}