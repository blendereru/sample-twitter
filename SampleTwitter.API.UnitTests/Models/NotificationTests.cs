using SampleTwitter.API.Models;

namespace SampleTwitter.API.UnitTests.Models;

public class NotificationTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidReply_SetsProperties()
    {
        // Arrange
        const long recipientId = 1;
        const long actorId = 2;
        const long targetPostId = 10;
        const long sourcePostId = 20;

        // Act
        var notification = Notification.Create(
            recipientId,
            actorId,
            NotificationType.Reply,
            targetPostId,
            sourcePostId,
            FixedNow);

        // Assert
        Assert.Equal(recipientId, notification.RecipientId);
        Assert.Equal(actorId, notification.ActorId);
        Assert.Equal(NotificationType.Reply, notification.Type);
        Assert.Equal(targetPostId, notification.TargetPostId);
        Assert.Equal(sourcePostId, notification.SourcePostId);
        Assert.Equal(FixedNow, notification.CreatedAt);
        Assert.Null(notification.ReadAt);
    }

    [Fact]
    public void Create_ValidQuote_SetsProperties()
    {
        // Arrange
        const long recipientId = 1;
        const long actorId = 2;
        const long targetPostId = 10;
        const long sourcePostId = 30;

        // Act
        var notification = Notification.Create(
            recipientId,
            actorId,
            NotificationType.Quote,
            targetPostId,
            sourcePostId,
            FixedNow);

        // Assert
        Assert.Equal(recipientId, notification.RecipientId);
        Assert.Equal(actorId, notification.ActorId);
        Assert.Equal(NotificationType.Quote, notification.Type);
        Assert.Equal(targetPostId, notification.TargetPostId);
        Assert.Equal(sourcePostId, notification.SourcePostId);
        Assert.Equal(FixedNow, notification.CreatedAt);
        Assert.Null(notification.ReadAt);
    }

    [Fact]
    public void Create_ValidRepost_SetsPropertiesWithNullSourcePostId()
    {
        // Arrange
        const long recipientId = 1;
        const long actorId = 2;
        const long targetPostId = 10;

        // Act
        var notification = Notification.Create(
            recipientId,
            actorId,
            NotificationType.Repost,
            targetPostId,
            now: FixedNow);

        // Assert
        Assert.Equal(recipientId, notification.RecipientId);
        Assert.Equal(actorId, notification.ActorId);
        Assert.Equal(NotificationType.Repost, notification.Type);
        Assert.Equal(targetPostId, notification.TargetPostId);
        Assert.Null(notification.SourcePostId);
        Assert.Equal(FixedNow, notification.CreatedAt);
        Assert.Null(notification.ReadAt);
    }

    [Fact]
    public void Create_SameRecipientAndActor_ThrowsArgumentException()
    {
        // Arrange
        const long sameUserId = 5;

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Notification.Create(sameUserId, sameUserId, NotificationType.Repost, targetPostId: 10));
    }

    [Theory]
    [InlineData(0, 2, 10)]
    [InlineData(-1, 2, 10)]
    [InlineData(1, 0, 10)]
    [InlineData(1, -1, 10)]
    [InlineData(1, 2, 0)]
    [InlineData(1, 2, -5)]
    public void Create_NonPositiveIds_ThrowsArgumentOutOfRangeException(long recipientId, long actorId, long targetPostId)
    {
        // Arrange & Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Notification.Create(recipientId, actorId, NotificationType.Repost, targetPostId));
    }

    [Theory]
    [InlineData(NotificationType.Reply, null)]
    [InlineData(NotificationType.Reply, 0L)]
    [InlineData(NotificationType.Reply, -3L)]
    [InlineData(NotificationType.Quote, null)]
    [InlineData(NotificationType.Quote, 0L)]
    [InlineData(NotificationType.Quote, -3L)]
    public void Create_ReplyOrQuoteWithoutPositiveSourcePostId_ThrowsArgumentException(
        NotificationType type,
        long? sourcePostId)
    {
        // Arrange & Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Notification.Create(recipientId: 1, actorId: 2, type, targetPostId: 10, sourcePostId: sourcePostId));
    }

    [Fact]
    public void Create_RepostWithSourcePostId_ThrowsArgumentException()
    {
        // Arrange
        const long unexpectedSourcePostId = 99;

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Notification.Create(recipientId: 1, actorId: 2, NotificationType.Repost, targetPostId: 10, sourcePostId: unexpectedSourcePostId));
    }

    [Fact]
    public void Create_UndefinedNotificationType_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        const NotificationType invalidType = (NotificationType)999;

        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Notification.Create(recipientId: 1, actorId: 2, invalidType, targetPostId: 10));
    }

    [Fact]
    public void MarkRead_UnreadNotification_SetsReadAtAndReturnsTrue()
    {
        // Arrange
        var notification = Notification.Create(1, 2, NotificationType.Repost, 10, now: FixedNow);
        var readAt = FixedNow.AddHours(1);

        // Act
        var changed = notification.MarkRead(readAt);

        // Assert
        Assert.True(changed);
        Assert.Equal(readAt, notification.ReadAt);
    }

    [Fact]
    public void MarkRead_AlreadyReadNotification_ReturnsFalseAndPreservesOriginalReadAt()
    {
        // Arrange
        var notification = Notification.Create(1, 2, NotificationType.Repost, 10, now: FixedNow);
        var firstReadAt = FixedNow.AddHours(1);
        var secondReadAt = firstReadAt.AddMinutes(5);
        notification.MarkRead(firstReadAt);

        // Act
        var changed = notification.MarkRead(secondReadAt);

        // Assert
        Assert.False(changed);
        Assert.Equal(firstReadAt, notification.ReadAt);
    }
}
