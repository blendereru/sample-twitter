using Microsoft.EntityFrameworkCore;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.Data;
using SampleTwitter.API.Exceptions;
using SampleTwitter.API.Models;
using SampleTwitter.API.Results;

namespace SampleTwitter.API.Services;

public class NotificationService : INotificationService
{
    public const int DefaultPageSize = 30;
    public const int MaxPageSize = 50;

    private readonly ApplicationContext _applicationContext;
    private readonly INotificationNotifier _notificationNotifier;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(
        ApplicationContext applicationContext,
        INotificationNotifier notificationNotifier,
        ILogger<NotificationService> logger)
    {
        _applicationContext = applicationContext;
        _notificationNotifier = notificationNotifier;
        _logger = logger;
    }

    public async Task<IReadOnlyList<NotificationResult>> GetNotifications(
        long recipientId,
        long? before = null,
        long? after = null,
        int limit = DefaultPageSize,
        CancellationToken ct = default)
    {
        var pageSize = Math.Clamp(limit, 1, MaxPageSize);

        var query = _applicationContext.Notifications
            .AsNoTracking()
            .Where(n => n.RecipientId == recipientId);

        if (after.HasValue)
        {
            var catchUpRows = await query
                .Where(n => n.Id > after.Value)
                .OrderBy(n => n.CreatedAt)
                .ThenBy(n => n.Id)
                .Take(pageSize)
                .Select(n => new NotificationProjection(
                    n.Id,
                    n.RecipientId,
                    n.Type,
                    n.Actor.Id,
                    n.Actor.Username,
                    n.Actor.ImageUrl,
                    n.TargetPost.Id,
                    n.TargetPost.Text,
                    n.TargetPost.ImageUrl,
                    n.SourcePost == null ? null : n.SourcePost.Id,
                    n.SourcePost == null ? null : n.SourcePost.Text,
                    n.SourcePost == null ? null : n.SourcePost.ImageUrl,
                    n.CreatedAt,
                    n.ReadAt))
                .ToListAsync(ct);

            return catchUpRows.Select(ToResult).ToList();
        }

        if (before.HasValue)
        {
            query = query.Where(n => n.Id < before.Value);
        }

        var rows = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Take(pageSize)
            .Select(n => new NotificationProjection(
                n.Id,
                n.RecipientId,
                n.Type,
                n.Actor.Id,
                n.Actor.Username,
                n.Actor.ImageUrl,
                n.TargetPost.Id,
                n.TargetPost.Text,
                n.TargetPost.ImageUrl,
                n.SourcePost == null ? null : n.SourcePost.Id,
                n.SourcePost == null ? null : n.SourcePost.Text,
                n.SourcePost == null ? null : n.SourcePost.ImageUrl,
                n.CreatedAt,
                n.ReadAt))
            .ToListAsync(ct);

        return rows.Select(ToResult).ToList();
    }

    public Task<int> GetUnreadCount(long recipientId, CancellationToken ct = default)
    {
        return _applicationContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.RecipientId == recipientId && n.ReadAt == null, ct);
    }

    public async Task MarkAllAsRead(long recipientId, CancellationToken ct = default)
    {
        var readAt = DateTimeOffset.UtcNow;

        var updatedCount = await _applicationContext.Notifications
            .Where(n => n.RecipientId == recipientId && n.ReadAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(n => n.ReadAt, readAt),
                ct);

        if (updatedCount == 0)
        {
            return;
        }

        _logger.LogInformation(
            "Marked {Count} notifications as read for user {RecipientId}",
            updatedCount,
            recipientId);

        await TryPushNotificationsRead(new NotificationsReadResult(recipientId, null, readAt), ct);
    }

    public async Task MarkAsRead(long notificationId, long recipientId, CancellationToken ct = default)
    {
        var notification = await _applicationContext.Notifications
            .SingleOrDefaultAsync(n => n.Id == notificationId, ct);

        if (notification is null)
        {
            _logger.LogWarning("Mark notification as read failed — notification {NotificationId} not found", notificationId);
            throw new NotificationNotFoundException($"Notification with id {notificationId} was not found.");
        }

        if (notification.RecipientId != recipientId)
        {
            _logger.LogWarning(
                "Mark notification as read forbidden — user {UserId} does not own notification {NotificationId}",
                recipientId,
                notificationId);
            throw new ForbiddenException(
                $"User {recipientId} attempted to mark notification {notificationId} owned by user {notification.RecipientId} as read.");
        }

        if (!notification.MarkRead())
        {
            return;
        }

        await _applicationContext.SaveChangesAsync(ct);

        await TryPushNotificationsRead(
            new NotificationsReadResult(recipientId, notification.Id, notification.ReadAt!.Value),
            ct);
    }

    public Task NotifyReply(long recipientId, long actorId, long targetPostId, long sourcePostId, CancellationToken ct = default)
        => CreateAndPushNotification(recipientId, actorId, NotificationType.Reply, targetPostId, sourcePostId, ct);

    public Task NotifyQuote(long recipientId, long actorId, long targetPostId, long sourcePostId, CancellationToken ct = default)
        => CreateAndPushNotification(recipientId, actorId, NotificationType.Quote, targetPostId, sourcePostId, ct);

    public Task NotifyRepost(long recipientId, long actorId, long targetPostId, CancellationToken ct = default)
        => CreateAndPushNotification(recipientId, actorId, NotificationType.Repost, targetPostId, null, ct);

    public async Task RemoveRepostNotification(long actorId, long targetPostId, CancellationToken ct = default)
    {
        var notifications = await _applicationContext.Notifications
            .IgnoreQueryFilters()
            .Where(n => n.ActorId == actorId
                        && n.TargetPostId == targetPostId
                        && n.Type == NotificationType.Repost)
            .ToListAsync(ct);

        if (notifications.Count == 0)
        {
            return;
        }

        var removedItems = notifications
            .Select(n => new NotificationRemovedResult(n.Id, n.RecipientId, n.ReadAt is null))
            .ToList();

        _applicationContext.Notifications.RemoveRange(notifications);
        await _applicationContext.SaveChangesAsync(ct);

        foreach (var removed in removedItems)
        {
            await TryPushNotificationRemoved(removed, ct);
        }
    }

    public async Task RemoveNotificationsForPost(long postId, CancellationToken ct = default)
    {
        var notifications = await _applicationContext.Notifications
            .IgnoreQueryFilters()
            .Where(n => n.SourcePostId == postId || n.TargetPostId == postId)
            .ToListAsync(ct);

        if (notifications.Count == 0)
        {
            return;
        }

        var removedItems = notifications
            .Select(n => new NotificationRemovedResult(n.Id, n.RecipientId, n.ReadAt is null))
            .ToList();

        _applicationContext.Notifications.RemoveRange(notifications);
        await _applicationContext.SaveChangesAsync(ct);

        foreach (var removed in removedItems)
        {
            await TryPushNotificationRemoved(removed, ct);
        }
    }

    private async Task CreateAndPushNotification(
        long recipientId,
        long actorId,
        NotificationType type,
        long targetPostId,
        long? sourcePostId,
        CancellationToken ct)
    {
        if (recipientId == actorId)
        {
            return;
        }

        var notification = Notification.Create(recipientId, actorId, type, targetPostId, sourcePostId);

        _applicationContext.Notifications.Add(notification);
        await _applicationContext.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Notification {NotificationId} ({Type}) created for user {RecipientId} by actor {ActorId} on post {TargetPostId}",
            notification.Id,
            type,
            recipientId,
            actorId,
            targetPostId);

        var projection = await _applicationContext.Notifications
            .AsNoTracking()
            .Where(n => n.Id == notification.Id)
            .Select(n => new NotificationProjection(
                n.Id,
                n.RecipientId,
                n.Type,
                n.Actor.Id,
                n.Actor.Username,
                n.Actor.ImageUrl,
                n.TargetPost.Id,
                n.TargetPost.Text,
                n.TargetPost.ImageUrl,
                n.SourcePost == null ? null : n.SourcePost.Id,
                n.SourcePost == null ? null : n.SourcePost.Text,
                n.SourcePost == null ? null : n.SourcePost.ImageUrl,
                n.CreatedAt,
                n.ReadAt))
            .SingleOrDefaultAsync(ct);

        if (projection is null)
        {
            return;
        }

        var result = ToResult(projection);

        try
        {
            await _notificationNotifier.NotificationCreated(result, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to push real-time notification {NotificationId} to user {RecipientId}",
                notification.Id,
                recipientId);
        }
    }

    private async Task TryPushNotificationRemoved(NotificationRemovedResult removed, CancellationToken ct)
    {
        try
        {
            await _notificationNotifier.NotificationRemoved(removed, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to push real-time notification removal {NotificationId} to user {RecipientId}",
                removed.NotificationId,
                removed.RecipientId);
        }
    }

    private async Task TryPushNotificationsRead(NotificationsReadResult read, CancellationToken ct)
    {
        try
        {
            await _notificationNotifier.NotificationsRead(read, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to push real-time notifications read update to user {RecipientId}",
                read.RecipientId);
        }
    }

    private static NotificationResult ToResult(NotificationProjection p) =>
        new(
            p.Id,
            p.RecipientId,
            p.Type.ToString(),
            new NotificationActorResult(p.ActorId, p.ActorUsername, p.ActorImageUrl),
            new NotificationPostSnippetResult(p.TargetPostId, p.TargetPostText, p.TargetPostImageUrl),
            p.SourcePostId.HasValue
                ? new NotificationPostSnippetResult(p.SourcePostId.Value, p.SourcePostText, p.SourcePostImageUrl)
                : null,
            p.CreatedAt,
            p.ReadAt);

    private sealed record NotificationProjection(
        long Id,
        long RecipientId,
        NotificationType Type,
        long ActorId,
        string ActorUsername,
        string? ActorImageUrl,
        long TargetPostId,
        string? TargetPostText,
        string? TargetPostImageUrl,
        long? SourcePostId,
        string? SourcePostText,
        string? SourcePostImageUrl,
        DateTimeOffset CreatedAt,
        DateTimeOffset? ReadAt);
}