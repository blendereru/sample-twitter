namespace SampleTwitter.API.Exceptions;

public class MessageNotFoundException : AppException
{
    public MessageNotFoundException(string internalMessage)
        : base(internalMessage, "Message not found.", StatusCodes.Status404NotFound, "Message not found")
    {
    }
}