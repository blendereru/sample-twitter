using SampleTwitter.API.Results;

namespace SampleTwitter.API.Abstractions;

public interface INotificationNotifier
{
    Task NotificationCreated(NotificationResult notification, CancellationToken ct = default);
    Task NotificationRemoved(NotificationRemovedResult removed, CancellationToken ct = default);
    Task NotificationsRead(NotificationsReadResult read, CancellationToken ct = default);
}