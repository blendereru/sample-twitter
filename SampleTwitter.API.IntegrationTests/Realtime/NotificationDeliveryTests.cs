using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.Data;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.IntegrationTests.Infrastructure;
using SampleTwitter.API.Results;

namespace SampleTwitter.API.IntegrationTests.Realtime;

public class NotificationDeliveryTests : IntegrationTestBase
{
    public NotificationDeliveryTests(ApiWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Connect_WithoutCookie_Fails401()
    {
        // Arrange
        await using var connection = NotificationHubClient.BuildConnection(Factory, cookie: null);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
    }

    [Fact]
    public async Task Reply_AuthorConnected_ReceivesNotificationReceivedWithCamelCasePayload()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Original post by Alice");

        await using var aliceHub = await NotificationHubClient.ConnectAsync(Factory, aliceCookie);

        // Act
        var response = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "Nice post!", ReplyId = post.Id });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var received = await aliceHub.WaitForNotificationAsync();
        var raw = await aliceHub.WaitForRawNotificationAsync();

        Assert.Equal("Reply", received.Type);
        Assert.Equal(bob.Id, received.Actor.Id);
        Assert.Equal("bob", received.Actor.Username);
        Assert.Equal(post.Id, received.TargetPost.Id);
        Assert.NotNull(received.SourcePost);
        Assert.Equal("Nice post!", received.SourcePost!.Text);

        Assert.True(raw.TryGetProperty("id", out _));
        Assert.True(raw.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "Reply");
        Assert.True(raw.TryGetProperty("actor", out _));
        Assert.True(raw.TryGetProperty("targetPost", out _));
        Assert.True(raw.TryGetProperty("sourcePost", out _));
        Assert.True(raw.TryGetProperty("createdAt", out _));
    }

    [Fact]
    public async Task Quote_AuthorConnected_ReceivesNotificationReceived()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Original post by Alice");

        await using var aliceHub = await NotificationHubClient.ConnectAsync(Factory, aliceCookie);

        // Act
        var response = await SendAuthedJson(HttpMethod.Post, "/api/posts", bobCookie,
            new CreatePostRequest { Text = "My take on this", QuoteId = post.Id });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var received = await aliceHub.WaitForNotificationAsync();
        Assert.Equal("Quote", received.Type);
        Assert.Equal(bob.Id, received.Actor.Id);
        Assert.Equal(post.Id, received.TargetPost.Id);
        Assert.NotNull(received.SourcePost);
        Assert.Equal("My take on this", received.SourcePost!.Text);
    }

    [Fact]
    public async Task Repost_AuthorConnected_ReceivesNotificationReceived()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Original post by Alice");

        await using var aliceHub = await NotificationHubClient.ConnectAsync(Factory, aliceCookie);

        // Act
        var response = await SendAuthed(HttpMethod.Post, $"/api/posts/{post.Id}/repost", bobCookie);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var received = await aliceHub.WaitForNotificationAsync();
        Assert.Equal("Repost", received.Type);
        Assert.Equal(bob.Id, received.Actor.Id);
        Assert.Equal(post.Id, received.TargetPost.Id);
        Assert.Null(received.SourcePost);
    }

    [Fact]
    public async Task UndoRepost_AuthorConnected_ReceivesNotificationRemoved()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        await using var aliceHub = await NotificationHubClient.ConnectAsync(Factory, aliceCookie);

        var repostResp = await SendAuthed(HttpMethod.Post, $"/api/posts/{post.Id}/repost", bobCookie);
        repostResp.EnsureSuccessStatusCode();
        var created = await aliceHub.WaitForNotificationAsync();

        // Act
        var undoResp = await SendAuthed(HttpMethod.Delete, $"/api/posts/{post.Id}/repost", bobCookie);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, undoResp.StatusCode);

        var removed = await aliceHub.WaitForRemovedAsync();
        Assert.Equal(created.Id, removed.NotificationId);
        Assert.True(removed.WasUnread);
    }

    [Fact]
    public async Task MarkAllAsRead_SyncsNotificationsReadAcrossTabs()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        await using var aliceTab2 = await NotificationHubClient.ConnectAsync(Factory, aliceCookie);

        var repostResp = await SendAuthed(HttpMethod.Post, $"/api/posts/{post.Id}/repost", bobCookie);
        repostResp.EnsureSuccessStatusCode();
        await aliceTab2.WaitForNotificationAsync();

        // Act
        var markAllResp = await SendAuthed(HttpMethod.Post, "/api/notifications/read", aliceCookie);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, markAllResp.StatusCode);

        var readEvent = await aliceTab2.WaitForReadAsync();
        Assert.Null(readEvent.NotificationId);
    }

    [Fact]
    public async Task UnrelatedUserConnected_DoesNotReceiveOtherUsersNotifications()
    {
        // Arrange
        var (alice, _) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var (carol, carolCookie) = await SeedAndSignIn("carol@example.com", "Sup3rSecret1!", username: "carol");

        var alicePost = await SeedPost(alice.Id, text: "Alice post");
        var carolPost = await SeedPost(carol.Id, text: "Carol post");

        await using var carolHub = await NotificationHubClient.ConnectAsync(Factory, carolCookie);

        // Act: 1) Bob reposts Alice's post (Carol must NOT receive this), 2) sentinel repost on Carol's post
        var aliceRepostResp = await SendAuthed(HttpMethod.Post, $"/api/posts/{alicePost.Id}/repost", bobCookie);
        var carolRepostResp = await SendAuthed(HttpMethod.Post, $"/api/posts/{carolPost.Id}/repost", bobCookie);

        // Assert
        Assert.Equal(HttpStatusCode.OK, aliceRepostResp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, carolRepostResp.StatusCode);

        var firstForCarol = await carolHub.WaitForNotificationAsync();
        Assert.Equal(carolPost.Id, firstForCarol.TargetPost.Id);
    }

    [Fact]
    public async Task Reply_WhenNotifierThrows_StillReturns201AndPersistsNotification()
    {
        // Arrange
        var alice = await SeedUser("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        using var failingFactory = Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<INotificationNotifier>();
                services.AddScoped<INotificationNotifier, ThrowingNotificationNotifier>();
            });
        });

        using var failingClient = failingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            AllowAutoRedirect = false
        });

        var replyReq = new HttpRequestMessage(HttpMethod.Post, "/api/posts")
        {
            Content = JsonContent.Create(new CreatePostRequest { Text = "Reply despite push failure", ReplyId = post.Id }),
            Headers = { { "Cookie", bobCookie } }
        };

        // Act
        var replyResp = await failingClient.SendAsync(replyReq);

        // Assert
        Assert.Equal(HttpStatusCode.Created, replyResp.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        Assert.Single(db.Notifications, n => n.RecipientId == alice.Id && n.TargetPostId == post.Id);
    }

    [Fact]
    public async Task Repost_WhenNotifierThrows_StillReturns200AndPersistsNotification()
    {
        // Arrange
        var alice = await SeedUser("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (_, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var post = await SeedPost(alice.Id, text: "Alice post");

        using var failingFactory = Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<INotificationNotifier>();
                services.AddScoped<INotificationNotifier, ThrowingNotificationNotifier>();
            });
        });

        using var failingClient = failingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            AllowAutoRedirect = false
        });

        var repostReq = new HttpRequestMessage(HttpMethod.Post, $"/api/posts/{post.Id}/repost")
        {
            Headers = { { "Cookie", bobCookie } }
        };

        // Act
        var repostResp = await failingClient.SendAsync(repostReq);

        // Assert
        Assert.Equal(HttpStatusCode.OK, repostResp.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        Assert.Single(db.Notifications, n => n.RecipientId == alice.Id && n.TargetPostId == post.Id);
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

    private sealed class ThrowingNotificationNotifier : INotificationNotifier
    {
        public Task NotificationCreated(NotificationResult notification, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SignalR push failure.");

        public Task NotificationRemoved(NotificationRemovedResult removed, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SignalR push failure.");

        public Task NotificationsRead(NotificationsReadResult read, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SignalR push failure.");
    }
}
