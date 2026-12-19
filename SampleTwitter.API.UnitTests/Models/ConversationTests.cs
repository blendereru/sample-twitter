using SampleTwitter.API.Exceptions;
using SampleTwitter.API.Models;

namespace SampleTwitter.API.UnitTests.Models;

public class ConversationTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 21, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(5, 12, 5, 12)]
    [InlineData(12, 5, 5, 12)]
    public void Start_OrdersParticipantIds_RegardlessOfInitiator(
        long initiatorId,
        long recipientId,
        long expectedA,
        long expectedB)
    {
        // Act
        var conversation = Conversation.Start(initiatorId, recipientId, FixedNow);

        // Assert
        Assert.Equal(expectedA, conversation.ParticipantAId);
        Assert.Equal(expectedB, conversation.ParticipantBId);
        Assert.Equal(FixedNow, conversation.CreatedAt);
        Assert.Null(conversation.LastMessageAt);
    }

    [Fact]
    public void Start_WithSameUser_ThrowsSelfMessageException()
    {
        // Act & Assert
        Assert.Throws<SelfMessageException>(() => Conversation.Start(7, 7, FixedNow));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(-1, 5)]
    [InlineData(5, 0)]
    [InlineData(5, -2)]
    public void Start_WithNonPositiveUserId_ThrowsArgumentOutOfRangeException(long initiatorId, long recipientId)
    {
        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => Conversation.Start(initiatorId, recipientId, FixedNow));
    }

    [Fact]
    public void SendMessage_ByParticipant_TrimsTextAndUpdatesLastMessageAt()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var sentAt = FixedNow.AddMinutes(5);

        // Act
        var message = conversation.SendMessage(1, "  hello there  ", sentAt);

        // Assert
        Assert.Equal(1, message.SenderId);
        Assert.Equal("hello there", message.Text);
        Assert.Equal(sentAt, message.SentAt);
        Assert.Equal(sentAt, conversation.LastMessageAt);
        Assert.Single(conversation.Messages);
    }

    [Fact]
    public void SendMessage_ByNonParticipant_ThrowsForbiddenException()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);

        // Act & Assert
        Assert.Throws<ForbiddenException>(() => conversation.SendMessage(99, "intruder", FixedNow.AddMinutes(1)));
        Assert.Empty(conversation.Messages);
        Assert.Null(conversation.LastMessageAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\n  ")]
    public void SendMessage_BlankText_ThrowsEmptyMessageException(string? text)
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);

        // Act & Assert
        Assert.Throws<EmptyMessageException>(() => conversation.SendMessage(1, text, FixedNow.AddMinutes(1)));
        Assert.Empty(conversation.Messages);
        Assert.Null(conversation.LastMessageAt);
    }

    [Fact]
    public void SendMessage_ExactlyMaxLength_Succeeds()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var maxText = new string('a', Message.MaxTextLength);

        // Act
        var message = conversation.SendMessage(2, $"  {maxText}  ", FixedNow.AddMinutes(1));

        // Assert
        Assert.Equal(maxText, message.Text);
    }

    [Fact]
    public void SendMessage_TooLong_ThrowsArgumentException()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var tooLong = new string('x', Message.MaxTextLength + 1);

        // Act & Assert
        var ex = Assert.Throws<ArgumentException>(() => conversation.SendMessage(1, tooLong, FixedNow.AddMinutes(1)));
        Assert.Equal("text", ex.ParamName);
        Assert.Empty(conversation.Messages);
    }

    [Fact]
    public void MarkAsRead_ByNonParticipant_ThrowsForbiddenException()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Hello", FixedNow.AddMinutes(1));

        // Act & Assert
        Assert.Throws<ForbiddenException>(() => conversation.MarkAsRead(99, FixedNow.AddMinutes(2)));
        Assert.Null(message.ReadAt);
    }

    [Fact]
    public void GetOtherParticipantId_ReturnsCounterpart()
    {
        // Arrange
        var conversation = Conversation.Start(10, 20, FixedNow);

        // Act & Assert
        Assert.Equal(20, conversation.GetOtherParticipantId(10));
        Assert.Equal(10, conversation.GetOtherParticipantId(20));
    }

    [Fact]
    public void GetOtherParticipantId_ForOutsider_ThrowsForbiddenException()
    {
        // Arrange
        var conversation = Conversation.Start(10, 20, FixedNow);

        // Act & Assert
        Assert.Throws<ForbiddenException>(() => conversation.GetOtherParticipantId(99));
    }

    [Fact]
    public void MarkAsRead_StampsReadAtOnceOnUnreadMessagesFromOtherParticipant()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var msg1 = conversation.SendMessage(1, "First from A", FixedNow.AddMinutes(1));
        var msgFromB = conversation.SendMessage(2, "Reply from B", FixedNow.AddMinutes(2));
        var firstReadAt = FixedNow.AddMinutes(5);
        var msg2 = conversation.SendMessage(1, "Second from A", FixedNow.AddMinutes(10));
        var secondReadAt = FixedNow.AddMinutes(15);

        // Act: B reads at +5m
        var returnedFirstReadAt = conversation.MarkAsRead(2, firstReadAt);

        // Assert: msg1 is stamped at firstReadAt; msgFromB (sent by reader) and msg2 (sent after +5m) stay null
        Assert.Equal(firstReadAt, returnedFirstReadAt);
        Assert.Equal(firstReadAt, msg1.ReadAt);
        Assert.Null(msgFromB.ReadAt);
        Assert.Null(msg2.ReadAt);

        // Act: B reads again at +15m
        var returnedSecondReadAt = conversation.MarkAsRead(2, secondReadAt);

        // Assert: msg1 preserves its original ReadAt; msg2 gets secondReadAt
        Assert.Equal(secondReadAt, returnedSecondReadAt);
        Assert.Equal(firstReadAt, msg1.ReadAt);
        Assert.Equal(secondReadAt, msg2.ReadAt);
        Assert.Null(msgFromB.ReadAt);
    }

    [Fact]
    public void MarkAsRead_WhenNoUnreadMessagesFromOtherParticipant_ReturnsNull()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        conversation.SendMessage(2, "Own message only", FixedNow.AddMinutes(1));

        // Act: no incoming messages from user 1
        var noIncomingResult = conversation.MarkAsRead(2, FixedNow.AddMinutes(2));

        // Arrange: user 1 sends a message and user 2 reads it once
        var fromA = conversation.SendMessage(1, "From A", FixedNow.AddMinutes(3));
        var firstReadAt = FixedNow.AddMinutes(4);
        var firstReadResult = conversation.MarkAsRead(2, firstReadAt);

        // Act: user 2 marks read again with nothing new unread
        var secondReadResult = conversation.MarkAsRead(2, FixedNow.AddMinutes(5));

        // Assert
        Assert.Null(noIncomingResult);
        Assert.Equal(firstReadAt, firstReadResult);
        Assert.Equal(firstReadAt, fromA.ReadAt);
        Assert.Null(secondReadResult);
    }

    [Fact]
    public void SetLastMessageAt_UpdatesAndClearsLastMessageAt()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var earlier = FixedNow.AddMinutes(1);
        conversation.SendMessage(1, "First", earlier);
        conversation.SendMessage(1, "Second", FixedNow.AddMinutes(5));

        // Act & Assert
        conversation.SetLastMessageAt(earlier);
        Assert.Equal(earlier, conversation.LastMessageAt);

        conversation.SetLastMessageAt(null);
        Assert.Null(conversation.LastMessageAt);
    }

    [Fact]
    public void MarkAsRead_IgnoresSoftDeletedMessages()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var deletedMsg = conversation.SendMessage(1, "Deleted before read", FixedNow.AddMinutes(1));
        deletedMsg.Delete(1, FixedNow.AddMinutes(2));

        // Act
        var readAt = conversation.MarkAsRead(2, FixedNow.AddMinutes(3));

        // Assert
        Assert.Null(readAt);
        Assert.Null(deletedMsg.ReadAt);
    }
}