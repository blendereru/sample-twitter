using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SampleTwitter.API.Data;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.IntegrationTests.Infrastructure;
using SampleTwitter.API.Models;

namespace SampleTwitter.API.IntegrationTests.Conversations;

public class EditMessageTests : IntegrationTestBase
{
    public EditMessageTests(ApiWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task EditMessage_BySender_Returns200PersistsTextAndEditedAtWithoutChangingLastMessageAtOrReadAt()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var sentAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Original message", sentAt);

        // Bob marks conversation read so ReadAt is populated
        var readResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{conversation.Id}/read")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.NoContent, readResp.StatusCode);

        DateTimeOffset? originalLastMessageAt;
        DateTimeOffset? originalReadAt;
        using (var beforeScope = Factory.Services.CreateScope())
        {
            var db = beforeScope.ServiceProvider.GetRequiredService<ApplicationContext>();
            originalLastMessageAt = db.Conversations.Single(c => c.Id == conversation.Id).LastMessageAt;
            originalReadAt = db.Messages.Single(m => m.Id == seeded.Id).ReadAt;
        }
        Assert.NotNull(originalLastMessageAt);
        Assert.NotNull(originalReadAt);

        // Act
        var response = await EditMessageRequest(aliceCookie, conversation.Id, seeded.Id, "  Edited message  ");

        // Assert HTTP response
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(body);
        Assert.Equal(seeded.Id, body.Id);
        Assert.Equal(conversation.Id, body.ConversationId);
        Assert.Equal(alice.Id, body.SenderId);
        Assert.Equal("alice", body.SenderUsername);
        Assert.Equal("Edited message", body.Text);
        Assert.Equal(sentAt.ToUnixTimeMilliseconds(), body.SentAt.ToUnixTimeMilliseconds());
        Assert.NotNull(body.ReadAt);
        Assert.Equal(originalReadAt.Value.ToUnixTimeMilliseconds(), body.ReadAt.Value.ToUnixTimeMilliseconds());
        Assert.NotNull(body.EditedAt);
        Assert.True(body.EditedAt.Value >= body.SentAt);

        // Assert DB state: LastMessageAt and ReadAt preserved
        using (var afterScope = Factory.Services.CreateScope())
        {
            var db = afterScope.ServiceProvider.GetRequiredService<ApplicationContext>();
            var savedMsg = db.Messages.Single(m => m.Id == seeded.Id);
            var savedConv = db.Conversations.Single(c => c.Id == conversation.Id);
            Assert.Equal("Edited message", savedMsg.Text);
            Assert.NotNull(savedMsg.EditedAt);
            Assert.Equal(originalReadAt, savedMsg.ReadAt);
            Assert.Equal(originalLastMessageAt, savedConv.LastMessageAt);
        }

        // Assert GetMessages and GetConversations reflect the edited text and EditedAt
        var messagesResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{conversation.Id}/messages")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.OK, messagesResp.StatusCode);
        var messages = await messagesResp.Content.ReadFromJsonAsync<List<MessageResponse>>();
        Assert.NotNull(messages);
        var fetchedMsg = Assert.Single(messages);
        Assert.Equal("Edited message", fetchedMsg.Text);
        Assert.NotNull(fetchedMsg.EditedAt);

        var convsResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/conversations")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.OK, convsResp.StatusCode);
        var convs = await convsResp.Content.ReadFromJsonAsync<List<ConversationResponse>>();
        Assert.NotNull(convs);
        var summary = Assert.Single(convs);
        Assert.NotNull(summary.LastMessage);
        Assert.Equal("Edited message", summary.LastMessage.Text);
        Assert.NotNull(summary.LastMessage.EditedAt);
        Assert.Equal(0, summary.UnreadCount);
    }

    [Fact]
    public async Task EditMessage_UnchangedText_Returns200WithoutSettingEditedAt()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Unchanged");

        // Act
        var response = await EditMessageRequest(aliceCookie, conversation.Id, seeded.Id, "  Unchanged  ");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(body);
        Assert.Equal("Unchanged", body.Text);
        Assert.Null(body.EditedAt);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        Assert.Null(db.Messages.Single(m => m.Id == seeded.Id).EditedAt);
    }

    [Fact]
    public async Task EditMessage_ByOtherParticipant_Returns403()
    {
        // Arrange
        var alice = await SeedUser("alice@example.com", "Sup3rSecret1!");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Alice's words");

        // Act
        var response = await EditMessageRequest(bobCookie, conversation.Id, seeded.Id, "Bob hijacked it");

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.Forbidden);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
        var saved = db.Messages.Single(m => m.Id == seeded.Id);
        Assert.Equal("Alice's words", saved.Text);
        Assert.Null(saved.EditedAt);
    }

    [Fact]
    public async Task EditMessage_ByOutsider_Returns403()
    {
        // Arrange
        var alice = await SeedUser("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var (_, carolCookie) = await SeedAndSignIn("carol@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Private");

        // Act
        var response = await EditMessageRequest(carolCookie, conversation.Id, seeded.Id, "Intruder edit");

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task EditMessage_MessageInDifferentConversation_Returns404()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var carol = await SeedUser("carol@example.com", "Sup3rSecret1!");

        var aliceBobConv = await SeedConversation(alice.Id, bob.Id);
        var aliceCarolConv = await SeedConversation(alice.Id, carol.Id);
        var aliceCarolMsg = await SeedMessage(aliceCarolConv.Id, alice.Id, "In Carol's thread");

        // Act: Alice tries to edit aliceCarolMsg via aliceBobConv URL
        var response = await EditMessageRequest(aliceCookie, aliceBobConv.Id, aliceCarolMsg.Id, "Cross-thread edit");

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EditMessage_NonExistentConversationOrMessage_Returns404()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);

        // Act
        var missingConvResp = await EditMessageRequest(aliceCookie, 999999, 1, "New text");
        var missingMsgResp = await EditMessageRequest(aliceCookie, conversation.Id, 999999, "New text");

        // Assert
        await missingConvResp.AssertProblemDetails(HttpStatusCode.NotFound);
        await missingMsgResp.AssertProblemDetails(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t ")]
    public async Task EditMessage_BlankText_Returns400(string? text)
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Original");

        // Act
        var response = await EditMessageRequest(aliceCookie, conversation.Id, seeded.Id, text);

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EditMessage_ExceedsMaxLength_Returns400ValidationProblemDetails()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Original");

        // Act
        var response = await EditMessageRequest(
            aliceCookie,
            conversation.Id,
            seeded.Id,
            new string('x', Message.MaxTextLength + 1));

        // Assert
        await response.AssertValidationProblemDetails("Text");
    }

    [Fact]
    public async Task EditMessage_Unauthenticated_Returns401()
    {
        // Act
        var response = await Client.PutAsJsonAsync("/api/conversations/1/messages/1", new EditMessageRequest { Text = "Hi" });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private Task<HttpResponseMessage> EditMessageRequest(string cookie, long conversationId, long messageId, string? text)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/conversations/{conversationId}/messages/{messageId}")
        {
            Content = JsonContent.Create(new EditMessageRequest { Text = text }),
            Headers = { { "Cookie", cookie } }
        };
        return Client.SendAsync(request);
    }
}