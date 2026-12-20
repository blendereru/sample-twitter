using System.Net;
using System.Net.Http.Json;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.IntegrationTests.Infrastructure;

namespace SampleTwitter.API.IntegrationTests.Notifications;

public class NotificationsTests : IntegrationTestBase
{
    public NotificationsTests(ApiWebApplicationFactory factory) : base(factory) { }

    [Theory]
    [InlineData("GET", "/api/notifications")]
    [InlineData("GET", "/api/notifications/unread-count")]
    [InlineData("POST", "/api/notifications/read")]
    [InlineData("POST", "/api/notifications/1/read")]
    public async Task Endpoint_WhenUnauthenticated_Returns401(string method, string url)
    {
        // Arrange
        var request = new HttpRequestMessage(new HttpMethod(method), url);

        // Act
        var response = await Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ReplyQuoteAndRepost_CreateNotificationsForPostAuthorNewestFirst()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Hello world from Alice!");

        var replyResp = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Great post!", ReplyId = post.Id });
        replyResp.EnsureSuccessStatusCode();

        var quoteResp = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Quoting Alice", QuoteId = post.Id });
        quoteResp.EnsureSuccessStatusCode();

        var repostResp = await SendAuthed(HttpMethod.Post, $"/api/posts/{post.Id}/repost", bobCookie);
        repostResp.EnsureSuccessStatusCode();

        // Act
        var countResp = await SendAuthed(HttpMethod.Get, "/api/notifications/unread-count", aliceCookie);
        var listResp = await SendAuthed(HttpMethod.Get, "/api/notifications", aliceCookie);

        // Assert
        Assert.Equal(HttpStatusCode.OK, countResp.StatusCode);
        var countBody = await countResp.Content.ReadFromJsonAsync<NotificationUnreadCountResponse>();
        Assert.NotNull(countBody);
        Assert.Equal(3, countBody.UnreadCount);

        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var items = await listResp.Content.ReadFromJsonAsync<List<NotificationResponse>>();
        Assert.NotNull(items);
        Assert.Equal(3, items.Count);

        Assert.Equal("Repost", items[0].Type);
        Assert.Null(items[0].SourcePost);
        Assert.Equal(post.Id, items[0].TargetPost.Id);
        Assert.Equal(bob.Id, items[0].Actor.Id);

        Assert.Equal("Quote", items[1].Type);
        Assert.NotNull(items[1].SourcePost);
        Assert.Equal("Quoting Alice", items[1].SourcePost!.Text);
        Assert.Equal(post.Id, items[1].TargetPost.Id);

        Assert.Equal("Reply", items[2].Type);
        Assert.NotNull(items[2].SourcePost);
        Assert.Equal("Great post!", items[2].SourcePost!.Text);
        Assert.Equal(post.Id, items[2].TargetPost.Id);
    }

    [Fact]
    public async Task SelfInteractions_DoNotCreateNotifications()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var post = await SeedPost(alice.Id, text: "Alice's post");

        // Act
        var replyResp = await SendAuthedJson(HttpMethod.Post, "/api/posts", aliceCookie,
            new CreatePostRequest { Text = "Self reply", ReplyId = post.Id });
        var quoteResp = await SendAuthedJson(HttpMethod.Post, "/api/posts", aliceCookie,
            new CreatePostRequest { Text = "Self quote", QuoteId = post.Id });
        var repostResp = await SendAuthed(HttpMethod.Post, $"/api/posts/{post.Id}/repost", aliceCookie);

        // Assert
        Assert.Equal(HttpStatusCode.Created, replyResp.StatusCode);
        Assert.Equal(HttpStatusCode.Created, quoteResp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repostResp.StatusCode);

        var listResp = await SendAuthed(HttpMethod.Get, "/api/notifications", aliceCookie);
        var items = await listResp.Content.ReadFromJsonAsync<List<NotificationResponse>>();
        Assert.NotNull(items);
        Assert.Empty(items);
    }

    [Fact]
    public async Task MarkAsRead_ByNonOwner_Returns403()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        var replyResp = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Reply 1", ReplyId = post.Id });
        replyResp.EnsureSuccessStatusCode();

        var items = await (await SendAuthed(HttpMethod.Get, "/api/notifications", aliceCookie))
            .Content.ReadFromJsonAsync<List<NotificationResponse>>();
        var notificationId = items!.Single().Id;

        // Act
        var response = await SendAuthed(HttpMethod.Post, $"/api/notifications/{notificationId}/read", bobCookie);

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task MarkAsRead_NonExistentNotification_Returns404()
    {
        // Arrange
        var (_, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");

        // Act
        var response = await SendAuthed(HttpMethod.Post, "/api/notifications/999999/read", aliceCookie);

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task MarkAsRead_SingleNotification_Returns204AndDecrementsUnreadCount()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Reply 1", ReplyId = post.Id });
        await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Quote 1", QuoteId = post.Id });

        var items = await (await SendAuthed(HttpMethod.Get, "/api/notifications", aliceCookie))
            .Content.ReadFromJsonAsync<List<NotificationResponse>>();
        var firstNotificationId = items![0].Id;

        // Act
        var response = await SendAuthed(HttpMethod.Post, $"/api/notifications/{firstNotificationId}/read", aliceCookie);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var countBody = await (await SendAuthed(HttpMethod.Get, "/api/notifications/unread-count", aliceCookie))
            .Content.ReadFromJsonAsync<NotificationUnreadCountResponse>();
        Assert.NotNull(countBody);
        Assert.Equal(1, countBody.UnreadCount);
    }

    [Fact]
    public async Task MarkAllAsRead_Returns204AndClearsUnreadCount()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Reply 1", ReplyId = post.Id });
        await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Quote 1", QuoteId = post.Id });

        // Act
        var response = await SendAuthed(HttpMethod.Post, "/api/notifications/read", aliceCookie);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var countBody = await (await SendAuthed(HttpMethod.Get, "/api/notifications/unread-count", aliceCookie))
            .Content.ReadFromJsonAsync<NotificationUnreadCountResponse>();
        Assert.NotNull(countBody);
        Assert.Equal(0, countBody.UnreadCount);
    }

    [Fact]
    public async Task UndoRepost_RemovesRepostNotification()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        var repostResp = await SendAuthed(HttpMethod.Post, $"/api/posts/{post.Id}/repost", bobCookie);
        repostResp.EnsureSuccessStatusCode();

        // Act
        var undoResp = await SendAuthed(HttpMethod.Delete, $"/api/posts/{post.Id}/repost", bobCookie);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, undoResp.StatusCode);

        var countBody = await (await SendAuthed(HttpMethod.Get, "/api/notifications/unread-count", aliceCookie))
            .Content.ReadFromJsonAsync<NotificationUnreadCountResponse>();
        Assert.Equal(0, countBody!.UnreadCount);

        var items = await (await SendAuthed(HttpMethod.Get, "/api/notifications", aliceCookie))
            .Content.ReadFromJsonAsync<List<NotificationResponse>>();
        Assert.NotNull(items);
        Assert.Empty(items);
    }

    [Fact]
    public async Task DeleteReply_RemovesReplyNotification()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        var replyResp = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Temporary reply", ReplyId = post.Id });
        replyResp.EnsureSuccessStatusCode();
        var replyBody = await replyResp.Content.ReadFromJsonAsync<CreatePostResponse>();

        // Act
        var deleteResp = await SendAuthed(HttpMethod.Delete, $"/api/posts/{replyBody!.PostId}", bobCookie);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        var countBody = await (await SendAuthed(HttpMethod.Get, "/api/notifications/unread-count", aliceCookie))
            .Content.ReadFromJsonAsync<NotificationUnreadCountResponse>();
        Assert.Equal(0, countBody!.UnreadCount);

        var items = await (await SendAuthed(HttpMethod.Get, "/api/notifications", aliceCookie))
            .Content.ReadFromJsonAsync<List<NotificationResponse>>();
        Assert.NotNull(items);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetNotifications_WithBeforeCursor_ReturnsOlderNotificationsNewestFirst()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        for (var i = 1; i <= 3; i++)
        {
            var resp = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
                new CreatePostRequest { Text = $"Reply #{i}", ReplyId = post.Id });
            resp.EnsureSuccessStatusCode();
        }

        var firstPage = await (await SendAuthed(HttpMethod.Get, "/api/notifications?limit=2", aliceCookie))
            .Content.ReadFromJsonAsync<List<NotificationResponse>>();
        var oldestOnFirstPageId = firstPage![1].Id;

        // Act
        var response = await SendAuthed(HttpMethod.Get, $"/api/notifications?before={oldestOnFirstPageId}&limit=2", aliceCookie);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var olderPage = await response.Content.ReadFromJsonAsync<List<NotificationResponse>>();
        Assert.NotNull(olderPage);
        var single = Assert.Single(olderPage);
        Assert.Equal("Reply #1", single.SourcePost!.Text);
    }

    [Fact]
    public async Task GetNotifications_WithAfterCursor_ReturnsNewerNotificationsOldestFirst()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        for (var i = 1; i <= 3; i++)
        {
            var resp = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
                new CreatePostRequest { Text = $"Reply #{i}", ReplyId = post.Id });
            resp.EnsureSuccessStatusCode();
        }

        var allNotifications = await (await SendAuthed(HttpMethod.Get, "/api/notifications", aliceCookie))
            .Content.ReadFromJsonAsync<List<NotificationResponse>>();
        var oldestNotificationId = allNotifications![^1].Id;

        // Act
        var response = await SendAuthed(HttpMethod.Get, $"/api/notifications?after={oldestNotificationId}", aliceCookie);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var catchUp = await response.Content.ReadFromJsonAsync<List<NotificationResponse>>();
        Assert.NotNull(catchUp);
        Assert.Equal(2, catchUp.Count);
        Assert.Equal("Reply #2", catchUp[0].SourcePost!.Text);
        Assert.Equal("Reply #3", catchUp[1].SourcePost!.Text);
    }

    private Task<HttpResponseMessage> SendAuthed(HttpMethod method, string url, string cookie)
    {
        var req = new HttpRequestMessage(method, url)
        {
            Headers = { { "Cookie", cookie } }
        };
        return Client.SendAsync(req);
    }

    private Task<HttpResponseMessage> SendAuthedJson<T>(HttpMethod method, string url, string cookie, T payload)
    {
        var req = new HttpRequestMessage(method, url)
        {
            Content = JsonContent.Create(payload),
            Headers = { { "Cookie", cookie } }
        };
        return Client.SendAsync(req);
    }
}