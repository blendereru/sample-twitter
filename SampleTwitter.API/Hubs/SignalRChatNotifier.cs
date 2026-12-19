using Microsoft.AspNetCore.SignalR;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.Results;

namespace SampleTwitter.API.Hubs;

public class SignalRChatNotifier : IChatNotifier
{
    private readonly IHubContext<ChatHub, IChatClient> _hubContext;

    public SignalRChatNotifier(IHubContext<ChatHub, IChatClient> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task MessageSent(MessageNotification notification, CancellationToken ct = default)
    {
        var dto = new MessageResponse(
            notification.Id,
            notification.ConversationId,
            notification.SenderId,
            notification.SenderUsername,
            notification.Text,
            notification.SentAt);

        return _hubContext.Clients
            .Users(notification.RecipientId.ToString(), notification.SenderId.ToString())
            .MessageReceived(dto);
    }

    public Task MessageEdited(MessageEditedNotification notification, CancellationToken ct = default)
    {
        var dto = new MessageResponse(
            notification.Id,
            notification.ConversationId,
            notification.SenderId,
            notification.SenderUsername,
            notification.Text,
            notification.SentAt,
            notification.ReadAt,
            notification.EditedAt);

        return _hubContext.Clients
            .Users(notification.RecipientId.ToString(), notification.SenderId.ToString())
            .MessageEdited(dto);
    }

    public Task MessageDeleted(MessageDeletedNotification notification, CancellationToken ct = default)
    {
        var newLastMessage = notification.NewLastMessage is null
            ? null
            : new MessageResponse(
                notification.NewLastMessage.Id,
                notification.NewLastMessage.ConversationId,
                notification.NewLastMessage.SenderId,
                notification.NewLastMessage.SenderUsername,
                notification.NewLastMessage.Text,
                notification.NewLastMessage.SentAt,
                notification.NewLastMessage.ReadAt,
                notification.NewLastMessage.EditedAt);

        var dto = new MessageDeletedDto(
            notification.ConversationId,
            notification.MessageId,
            notification.SenderId,
            notification.WasUnread,
            newLastMessage);

        return _hubContext.Clients
            .Users(notification.RecipientId.ToString(), notification.SenderId.ToString())
            .MessageDeleted(dto);
    }

    public Task ConversationRead(ConversationReadNotification notification, CancellationToken ct = default)
    {
        var dto = new ConversationReadDto(
            notification.ConversationId,
            notification.ReaderId,
            notification.ReadAt);

        return _hubContext.Clients
            .User(notification.RecipientId.ToString())
            .ConversationRead(dto);
    }
}