namespace SampleTwitter.API.Exceptions;

public class NotificationNotFoundException : AppException
{
    public NotificationNotFoundException(string internalMessage)
        : base(internalMessage, "Notification not found.", StatusCodes.Status404NotFound, "Notification not found")
    {
    }
}