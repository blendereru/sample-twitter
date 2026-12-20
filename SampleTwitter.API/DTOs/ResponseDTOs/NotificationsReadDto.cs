namespace SampleTwitter.API.DTOs.ResponseDTOs;

public record NotificationsReadDto(long? NotificationId, DateTimeOffset ReadAt);