using SampleTwitter.API.DTOs.ResponseDTOs;

namespace SampleTwitter.API.Hubs;

public interface INotificationClient
{
    Task NotificationReceived(NotificationResponse notification);
    Task NotificationRemoved(NotificationRemovedDto removed);
    Task NotificationsRead(NotificationsReadDto read);
}