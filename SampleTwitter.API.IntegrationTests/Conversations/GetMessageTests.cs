using System.Net;
using System.Net.Http.Json;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.IntegrationTests.Infrastructure;

namespace SampleTwitter.API.IntegrationTests.Conversations;

public class GetMessageTests : IntegrationTestBase
{
    public GetMessageTests(ApiWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task GetMessage_ByParticipant_ReturnsMessageWithSentAtAndReadAt()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var sentAt = DateTimeOffset.UtcNow.AddMinutes(-2);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Check my timestamps", sentAt);

        // Act 1: before Bob reads it, ReadAt is null
        var beforeReadResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{conversation.Id}/messages/{seeded.Id}")
            {
                Headers = { { "Cookie", aliceCookie } }
            });
        Assert.Equal(HttpStatusCode.OK, beforeReadResp.StatusCode);

        var beforeRead = await beforeReadResp.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(beforeRead);
        Assert.Equal(seeded.Id, beforeRead.Id);
        Assert.Equal(conversation.Id, beforeRead.ConversationId);
        Assert.Equal(alice.Id, beforeRead.SenderId);
        Assert.Equal("alice", beforeRead.SenderUsername);
        Assert.Equal("Check my timestamps", beforeRead.Text);
        Assert.Equal(sentAt.ToUnixTimeMilliseconds(), beforeRead.SentAt.ToUnixTimeMilliseconds());
        Assert.Null(beforeRead.ReadAt);

        // Act 2: Bob marks conversation as read, then Bob fetches the message
        var readResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{conversation.Id}/read")
            {
                Headers = { { "Cookie", bobCookie } }
            });
        Assert.Equal(HttpStatusCode.NoContent, readResp.StatusCode);

        var afterReadResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{conversation.Id}/messages/{seeded.Id}")
            {
                Headers = { { "Cookie", bobCookie } }
            });
        Assert.Equal(HttpStatusCode.OK, afterReadResp.StatusCode);

        var afterRead = await afterReadResp.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(afterRead);
        Assert.NotNull(afterRead.ReadAt);
        Assert.True(afterRead.ReadAt.Value >= beforeRead.SentAt);
    }

    [Fact]
    public async Task GetMessage_ByOutsider_Returns403()
    {
        // Arrange
        var alice = await SeedUser("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var (_, carolCookie) = await SeedAndSignIn("carol@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var message = await SeedMessage(conversation.Id, alice.Id, "Private");

        // Act
        var response = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{conversation.Id}/messages/{message.Id}")
            {
                Headers = { { "Cookie", carolCookie } }
            });

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetMessage_MessageInDifferentConversation_Returns404()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var carol = await SeedUser("carol@example.com", "Sup3rSecret1!");

        var aliceBobConv = await SeedConversation(alice.Id, bob.Id);
        var bobCarolConv = await SeedConversation(bob.Id, carol.Id);
        var bobCarolMessage = await SeedMessage(bobCarolConv.Id, bob.Id, "Not Alice's conversation");

        // Act: Alice requests bobCarolMessage through her own aliceBobConv
        var response = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{aliceBobConv.Id}/messages/{bobCarolMessage.Id}")
            {
                Headers = { { "Cookie", aliceCookie } }
            });

        // Assert
        await response.AssertProblemDetails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetMessage_NonExistentConversationOrMessage_Returns404()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!");
        var conversation = await SeedConversation(alice.Id, bob.Id);

        // Act
        var missingConvResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "/api/conversations/999999/messages/1")
            {
                Headers = { { "Cookie", aliceCookie } }
            });
        var missingMsgResp = await Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, $"/api/conversations/{conversation.Id}/messages/999999")
            {
                Headers = { { "Cookie", aliceCookie } }
            });

        // Assert
        await missingConvResp.AssertProblemDetails(HttpStatusCode.NotFound);
        await missingMsgResp.AssertProblemDetails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetMessage_Unauthenticated_Returns401()
    {
        // Act
        var response = await Client.GetAsync("/api/conversations/1/messages/1");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}