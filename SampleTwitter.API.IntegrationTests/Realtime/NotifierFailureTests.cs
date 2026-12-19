using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.Data;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.IntegrationTests.Infrastructure;
using SampleTwitter.API.Results;

namespace SampleTwitter.API.IntegrationTests.Realtime;

public class NotifierFailureTests : IntegrationTestBase
{
    public NotifierFailureTests(ApiWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task SendMessage_WhenNotifierThrows_StillReturns201AndPersistsMessage()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);

        using var failingFactory = Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatNotifier>();
                services.AddScoped<IChatNotifier, ThrowingChatNotifier>();
            });
        });

        using var failingClient = failingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            AllowAutoRedirect = false
        });

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{conversation.Id}/messages")
        {
            Content = JsonContent.Create(new SendMessageRequest { Text = "Persisted despite push failure" }),
            Headers = { { "Cookie", aliceCookie } }
        };

        // Act
        var response = await failingClient.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(body);
        Assert.Equal("Persisted despite push failure", body.Text);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        Assert.Single(db.Messages, m => m.Id == body.Id && m.Text == "Persisted despite push failure");
    }

    [Fact]
    public async Task EditMessage_WhenNotifierThrows_StillReturns200AndPersistsEdit()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Original");

        using var failingFactory = Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatNotifier>();
                services.AddScoped<IChatNotifier, ThrowingChatNotifier>();
            });
        });

        using var failingClient = failingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            AllowAutoRedirect = false
        });

        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/conversations/{conversation.Id}/messages/{seeded.Id}")
        {
            Content = JsonContent.Create(new EditMessageRequest { Text = "Edited despite push failure" }),
            Headers = { { "Cookie", aliceCookie } }
        };

        // Act
        var response = await failingClient.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(body);
        Assert.Equal("Edited despite push failure", body.Text);
        Assert.NotNull(body.EditedAt);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        var saved = db.Messages.Single(m => m.Id == seeded.Id);
        Assert.Equal("Edited despite push failure", saved.Text);
        Assert.NotNull(saved.EditedAt);
    }

    [Fact]
    public async Task DeleteMessage_WhenNotifierThrows_StillReturns204AndDeletesMessage()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Delete despite push failure");

        using var failingFactory = Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatNotifier>();
                services.AddScoped<IChatNotifier, ThrowingChatNotifier>();
            });
        });

        using var failingClient = failingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            AllowAutoRedirect = false
        });

        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/conversations/{conversation.Id}/messages/{seeded.Id}")
        {
            Headers = { { "Cookie", aliceCookie } }
        };

        // Act
        var response = await failingClient.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        Assert.Empty(db.Messages);
        var rawDeleted = Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .IgnoreQueryFilters(db.Messages)
            .Single(m => m.Id == seeded.Id);
        Assert.True(rawDeleted.IsDeleted);
        Assert.NotNull(rawDeleted.DeletedAt);
    }

    private sealed class ThrowingChatNotifier : IChatNotifier
    {
        public Task MessageSent(MessageNotification notification, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SignalR push failure.");

        public Task MessageEdited(MessageEditedNotification notification, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SignalR push failure.");

        public Task MessageDeleted(MessageDeletedNotification notification, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SignalR push failure.");

        public Task ConversationRead(ConversationReadNotification notification, CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated SignalR push failure.");
    }
}