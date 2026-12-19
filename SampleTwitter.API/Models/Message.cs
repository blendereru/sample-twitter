using SampleTwitter.API.Exceptions;

namespace SampleTwitter.API.Models;

public class Message
{
    public const int MaxTextLength = 1000;

    public long Id { get; private set; }
    public long ConversationId { get; private set; }
    public Conversation Conversation { get; private set; } = null!;
    public long SenderId { get; private set; }
    public User Sender { get; private set; } = null!;
    public string Text { get; private set; } = null!;
    public DateTimeOffset SentAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public DateTimeOffset? EditedAt { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>
    /// Used by EF Core for materialization. Application code must use <see cref="Conversation.SendMessage"/>.
    /// </summary>
    private Message()
    {
    }

    internal static Message Create(long conversationId, long senderId, string text, DateTimeOffset sentAt)
    {
        return new Message
        {
            ConversationId = conversationId,
            SenderId = senderId,
            Text = text,
            SentAt = sentAt
        };
    }

    internal static string NormalizeText(string? text, string emptyErrorMessage)
    {
        var normalizedText = string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        if (normalizedText is null)
        {
            throw new EmptyMessageException(emptyErrorMessage);
        }

        if (normalizedText.Length > MaxTextLength)
        {
            throw new ArgumentException(
                $"Message text cannot exceed {MaxTextLength} characters.",
                nameof(text));
        }

        return normalizedText;
    }

    /// <summary>
    /// Updates the message text. Only the sender may edit the message.
    /// Returns <see langword="false"/> if the normalized text is unchanged.
    /// </summary>
    public bool Edit(long editorId, string? text, DateTimeOffset? now = null)
    {
        if (SenderId != editorId)
        {
            throw new ForbiddenException(
                $"User {editorId} attempted to edit message {Id} owned by user {SenderId}.");
        }

        var normalizedText = NormalizeText(
            text,
            $"User {editorId} attempted to edit message {Id} to be empty.");

        if (string.Equals(normalizedText, Text, StringComparison.Ordinal))
        {
            return false;
        }

        Text = normalizedText;
        EditedAt = now ?? DateTimeOffset.UtcNow;
        return true;
    }

    /// <summary>
    /// Soft-deletes the message. Only the sender may delete the message.
    /// Deleting an already deleted message is a no-op.
    /// </summary>
    public void Delete(long actorUserId, DateTimeOffset? now = null)
    {
        if (SenderId != actorUserId)
        {
            throw new ForbiddenException(
                $"User {actorUserId} attempted to delete message {Id} owned by user {SenderId}.");
        }

        if (IsDeleted)
        {
            return;
        }

        IsDeleted = true;
        DeletedAt = now ?? DateTimeOffset.UtcNow;
    }

    internal void MarkRead(DateTimeOffset readAt)
    {
        ReadAt ??= readAt;
    }
}