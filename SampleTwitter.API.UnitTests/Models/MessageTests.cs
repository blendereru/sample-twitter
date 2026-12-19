using SampleTwitter.API.Exceptions;
using SampleTwitter.API.Models;

namespace SampleTwitter.API.UnitTests.Models;

public class MessageTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 21, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Edit_BySender_TrimsTextUpdatesTextAndSetsEditedAt()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var sentAt = FixedNow.AddMinutes(1);
        var readAt = FixedNow.AddMinutes(2);
        var editedAt = FixedNow.AddMinutes(10);
        var message = conversation.SendMessage(1, "Original text", sentAt);
        conversation.MarkAsRead(2, readAt);

        // Act
        var changed = message.Edit(1, "  Updated text  ", editedAt);

        // Assert
        Assert.True(changed);
        Assert.Equal("Updated text", message.Text);
        Assert.Equal(editedAt, message.EditedAt);
        Assert.Equal(sentAt, message.SentAt);
        Assert.Equal(readAt, message.ReadAt);
    }

    [Fact]
    public void Edit_WithUnchangedTextAfterTrim_ReturnsFalseAndDoesNotSetEditedAt()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Same text", FixedNow.AddMinutes(1));

        // Act
        var changed = message.Edit(1, "   Same text   ", FixedNow.AddMinutes(5));

        // Assert
        Assert.False(changed);
        Assert.Equal("Same text", message.Text);
        Assert.Null(message.EditedAt);
    }

    [Fact]
    public void Edit_ByNonSender_ThrowsForbiddenException()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Original", FixedNow.AddMinutes(1));

        // Act & Assert
        Assert.Throws<ForbiddenException>(() => message.Edit(2, "Tampered", FixedNow.AddMinutes(2)));
        Assert.Equal("Original", message.Text);
        Assert.Null(message.EditedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\n  ")]
    public void Edit_BlankText_ThrowsEmptyMessageException(string? text)
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Original", FixedNow.AddMinutes(1));

        // Act & Assert
        Assert.Throws<EmptyMessageException>(() => message.Edit(1, text, FixedNow.AddMinutes(2)));
        Assert.Equal("Original", message.Text);
        Assert.Null(message.EditedAt);
    }

    [Fact]
    public void Edit_ExceedsMaxLength_ThrowsArgumentException()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Original", FixedNow.AddMinutes(1));
        var tooLong = new string('x', Message.MaxTextLength + 1);

        // Act & Assert
        var ex = Assert.Throws<ArgumentException>(() => message.Edit(1, tooLong, FixedNow.AddMinutes(2)));
        Assert.Equal("text", ex.ParamName);
        Assert.Equal("Original", message.Text);
        Assert.Null(message.EditedAt);
    }

    [Fact]
    public void Edit_MultipleTimes_UpdatesEditedAt()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "v1", FixedNow.AddMinutes(1));
        var firstEdit = FixedNow.AddMinutes(5);
        var secondEdit = FixedNow.AddDays(30);

        // Act
        Assert.True(message.Edit(1, "v2", firstEdit));
        Assert.Equal(firstEdit, message.EditedAt);

        Assert.True(message.Edit(1, "v3", secondEdit));

        // Assert
        Assert.Equal("v3", message.Text);
        Assert.Equal(secondEdit, message.EditedAt);
    }

    [Fact]
    public void Delete_BySender_SetsIsDeletedAndDeletedAt()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Mine", FixedNow.AddMinutes(1));
        var deletedAt = FixedNow.AddMinutes(5);

        // Act
        message.Delete(1, deletedAt);

        // Assert
        Assert.True(message.IsDeleted);
        Assert.Equal(deletedAt, message.DeletedAt);
        Assert.Equal("Mine", message.Text);
    }

    [Fact]
    public void Delete_WhenAlreadyDeleted_IsNoOpAndPreservesOriginalDeletedAt()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Mine", FixedNow.AddMinutes(1));
        var firstDeleteAt = FixedNow.AddMinutes(5);
        message.Delete(1, firstDeleteAt);

        // Act
        message.Delete(1, FixedNow.AddMinutes(10));

        // Assert
        Assert.True(message.IsDeleted);
        Assert.Equal(firstDeleteAt, message.DeletedAt);
    }

    [Fact]
    public void Delete_ByNonSender_ThrowsForbiddenException()
    {
        // Arrange
        var conversation = Conversation.Start(1, 2, FixedNow);
        var message = conversation.SendMessage(1, "Mine", FixedNow.AddMinutes(1));

        // Act & Assert
        Assert.Throws<ForbiddenException>(() => message.Delete(2, FixedNow.AddMinutes(2)));
        Assert.False(message.IsDeleted);
        Assert.Null(message.DeletedAt);
    }
}