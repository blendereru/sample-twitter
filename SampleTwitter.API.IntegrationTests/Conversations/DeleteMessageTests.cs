using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SampleTwitter.API.Data;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.IntegrationTests.Infrastructure;

namespace SampleTwitter.API.IntegrationTests.Conversations;

public class DeleteMessageTests : IntegrationTestBase
{
    public DeleteMessageTests(ApiWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task DeleteMessage_LatestMessage_Returns204SoftDeletesAndRecalculatesLastMessageAndUnreadCount()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var firstSentAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var secondSentAt = DateTimeOffset.UtcNow.AddMinutes(-2);
        var first = await SeedMessage(conversation.Id, alice.Id, "First message", firstSentAt);
        var second = await SeedMessage(conversation.Id, alice.Id, "Second message", secondSentAt);

        // Act
        var response = await DeleteMessageRequest(aliceCookie, conversation.Id, second.Id);

        // Assert HTTP 204
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // Assert DB: filtered out of default queries, retained in DB with IsDeleted=true and DeletedAt set,
        // and Conversation.LastMessageAt recalculated to first.SentAt
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
            Assert.False(db.Messages.Any(m => m.Id == second.Id));
            Assert.Single(db.Messages, m => m.Id == first.Id);

            var rawDeleted = db.Messages.IgnoreQueryFilters().Single(m => m.Id == second.Id);
            Assert.True(rawDeleted.IsDeleted);
            Assert.NotNull(rawDeleted.DeletedAt);
            Assert.Equal("Second message", rawDeleted.Text);

            var savedConv = db.Conversations.Single(c => c.Id == conversation.Id);
            Assert.NotNull(savedConv.LastMessageAt);
            Assert.Equal(firstSentAt.ToUnixTimeMilliseconds(), savedConv.LastMessageAt.Value.ToUnixTimeMilliseconds());
        }

        // Assert GetMessage and EditMessage return 404 for soft-deleted message
        var getDeletedResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{conversation.Id}/messages/{second.Id}")
            {
                Headers = { { "Cookie", aliceCookie } }
            });
        await getDeletedResp.AssertProblemDetails(HttpStatusCode.NotFound);

        var editDeletedResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Put, $"/api/conversations/{conversation.Id}/messages/{second.Id}")
            {
                Content = JsonContent.Create(new EditMessageRequest { Text = "Resurrect?" }),
                Headers = { { "Cookie", aliceCookie } }
            });
        await editDeletedResp.AssertProblemDetails(HttpStatusCode.NotFound);

        // Assert GetMessages does not return the soft-deleted message
        var messagesResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{conversation.Id}/messages")
            {
                Headers = { { "Cookie", bobCookie } }
            });
        Assert.Equal(HttpStatusCode.OK, messagesResp.StatusCode);
        var visibleMessages = await messagesResp.Content.ReadFromJsonAsync<List<MessageResponse>>();
        Assert.NotNull(visibleMessages);
        var remaining = Assert.Single(visibleMessages);
        Assert.Equal(first.Id, remaining.Id);

        // Assert GetConversations for Bob reflects first as LastMessage and UnreadCount decremented from 2 to 1
        var convsResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/conversations")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.OK, convsResp.StatusCode);
        var convs = await convsResp.Content.ReadFromJsonAsync<List<ConversationResponse>>();
        Assert.NotNull(convs);
        var summary = Assert.Single(convs);
        Assert.NotNull(summary.LastMessage);
        Assert.Equal(first.Id, summary.LastMessage.Id);
        Assert.Equal("First message", summary.LastMessage.Text);
        Assert.Equal(1, summary.UnreadCount);
    }

    [Fact]
    public async Task DeleteMessage_OnlyMessageInConversation_SetsLastMessageAtAndLastMessageToNull()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var onlyMessage = await SeedMessage(conversation.Id, alice.Id, "Only message");

        // Act
        var response = await DeleteMessageRequest(aliceCookie, conversation.Id, onlyMessage.Id);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
            Assert.Empty(db.Messages);
            var rawDeleted = db.Messages.IgnoreQueryFilters().Single(m => m.Id == onlyMessage.Id);
            Assert.True(rawDeleted.IsDeleted);
            Assert.NotNull(rawDeleted.DeletedAt);

            var savedConv = db.Conversations.Single(c => c.Id == conversation.Id);
            Assert.Null(savedConv.LastMessageAt);
        }

        var convsResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/conversations")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.OK, convsResp.StatusCode);
        var convs = await convsResp.Content.ReadFromJsonAsync<List<ConversationResponse>>();
        Assert.NotNull(convs);
        var summary = Assert.Single(convs);
        Assert.Null(summary.LastMessage);
        Assert.Null(summary.LastMessageAt);
        Assert.Equal(0, summary.UnreadCount);
    }

    [Fact]
    public async Task DeleteMessage_OlderMessage_PreservesLatestLastMessageAtAndLastMessage()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var firstSentAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var secondSentAt = DateTimeOffset.UtcNow.AddMinutes(-2);
        var first = await SeedMessage(conversation.Id, alice.Id, "Older", firstSentAt);
        var second = await SeedMessage(conversation.Id, bob.Id, "Newest", secondSentAt);

        // Act
        var response = await DeleteMessageRequest(aliceCookie, conversation.Id, first.Id);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
            Assert.Single(db.Messages, m => m.Id == second.Id);
            var savedConv = db.Conversations.Single(c => c.Id == conversation.Id);
            Assert.NotNull(savedConv.LastMessageAt);
            Assert.Equal(secondSentAt.ToUnixTimeMilliseconds(), savedConv.LastMessageAt.Value.ToUnixTimeMilliseconds());
        }

        var convsResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/conversations")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.OK, convsResp.StatusCode);
        var convs = await convsResp.Content.ReadFromJsonAsync<List<ConversationResponse>>();
        Assert.NotNull(convs);
        var summary = Assert.Single(convs);
        Assert.Equal(second.Id, summary.LastMessage?.Id);
    }

    [Fact]
    public async Task DeleteMessage_ByOtherParticipant_Returns403AndKeepsMessage()
    {
        // Arrange
        var alice = await SeedUser("alice@example.com", "Sup3rSecret1!");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Alice's message");

        // Act
        var response = await DeleteMessageRequest(bobCookie, conversation.Id, seeded.Id);

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.Forbidden);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        Assert.Single(db.Messages, m => m.Id == seeded.Id);
    }

    [Fact]
    public async Task DeleteMessage_ByOutsider_Returns403()
    {
        // Arrange
        var alice = await SeedUser("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var (_, carolCookie) = await SeedAndSignIn("carol@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Private");

        // Act
        var response = await DeleteMessageRequest(carolCookie, conversation.Id, seeded.Id);

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeleteMessage_MessageInDifferentConversation_Returns404()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var carol = await SeedUser("carol@example.com", "Sup3rSecret1!");

        var aliceBobConv = await SeedConversation(alice.Id, bob.Id);
        var aliceCarolConv = await SeedConversation(alice.Id, carol.Id);
        var aliceCarolMsg = await SeedMessage(aliceCarolConv.Id, alice.Id, "In Carol's thread");

        // Act: Alice tries to delete aliceCarolMsg via aliceBobConv URL
        var response = await DeleteMessageRequest(aliceCookie, aliceBobConv.Id, aliceCarolMsg.Id);

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.NotFound);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        Assert.Single(db.Messages, m => m.Id == aliceCarolMsg.Id);
    }

    [Fact]
    public async Task DeleteMessage_NonExistentConversationOrMessage_Returns404()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);

        // Act
        var missingConvResp = await DeleteMessageRequest(aliceCookie, 999999, 1);
        var missingMsgResp = await DeleteMessageRequest(aliceCookie, conversation.Id, 999999);

        // Assert
        await missingConvResp.AssertProblemDetails(HttpStatusCode.NotFound);
        await missingMsgResp.AssertProblemDetails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteMessage_AlreadyDeleted_Returns404()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Delete me twice");

        // Act
        var firstResp = await DeleteMessageRequest(aliceCookie, conversation.Id, seeded.Id);
        var secondResp = await DeleteMessageRequest(aliceCookie, conversation.Id, seeded.Id);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, firstResp.StatusCode);
        await secondResp.AssertProblemDetails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteMessage_Unauthenticated_Returns401()
    {
        // Act
        var response = await Client.DeleteAsync("/api/conversations/1/messages/1");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private Task<HttpResponseMessage> DeleteMessageRequest(string cookie, long conversationId, long messageId)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/conversations/{conversationId}/messages/{messageId}")
        {
            Headers = { { "Cookie", cookie } }
        };
        return Client.SendAsync(request);
    }
}