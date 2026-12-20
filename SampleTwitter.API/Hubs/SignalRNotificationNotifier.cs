using Microsoft.AspNetCore.SignalR;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.Results;

namespace SampleTwitter.API.Hubs;

public class SignalRNotificationNotifier : INotificationNotifier
{
    private readonly IHubContext<NotificationHub, INotificationClient> _hubContext;

    public SignalRNotificationNotifier(IHubContext<NotificationHub, INotificationClient> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task NotificationCreated(NotificationResult notification, CancellationToken ct = default)
    {
        var dto = new NotificationResponse(
            notification.Id,
            notification.Type,
            new NotificationActorDto(
                notification.Actor.Id,
                notification.Actor.Username,
                notification.Actor.ImageUrl),
            new NotificationPostSnippetDto(
                notification.TargetPost.Id,
                notification.TargetPost.Text,
                notification.TargetPost.ImageUrl),
            notification.SourcePost is null
                ? null
                : new NotificationPostSnippetDto(
                    notification.SourcePost.Id,
                    notification.SourcePost.Text,
                    notification.SourcePost.ImageUrl),
            notification.CreatedAt,
            notification.ReadAt);

        return _hubContext.Clients
            .User(notification.RecipientId.ToString())
            .NotificationReceived(dto);
    }

    public Task NotificationRemoved(NotificationRemovedResult removed, CancellationToken ct = default)
    {
        var dto = new NotificationRemovedDto(removed.NotificationId, removed.WasUnread);

        return _hubContext.Clients
            .User(removed.RecipientId.ToString())
            .NotificationRemoved(dto);
    }

    public Task NotificationsRead(NotificationsReadResult read, CancellationToken ct = default)
    {
        var dto = new NotificationsReadDto(read.NotificationId, read.ReadAt);

        return _hubContext.Clients
            .User(read.RecipientId.ToString())
            .NotificationsRead(dto);
    }
}