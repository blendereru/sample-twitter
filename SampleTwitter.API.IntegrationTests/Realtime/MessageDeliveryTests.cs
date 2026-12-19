using System.Net;
using System.Net.Http.Json;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.IntegrationTests.Infrastructure;

namespace SampleTwitter.API.IntegrationTests.Realtime;

public class MessageDeliveryTests : IntegrationTestBase
{
    public MessageDeliveryTests(ApiWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task SendMessage_RecipientConnected_ReceivesMessageReceivedWithExactCamelCasePayload()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);

        await using var bobHub = await ChatHubClient.ConnectAsync(Factory, bobCookie);

        // Act
        var response = await SendMessage(aliceCookie, conversation.Id, "Hello real-time!");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sent = await response.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(sent);

        // Assert typed payload + raw camelCase JSON wire contract
        var received = await bobHub.WaitForMessageAsync();
        var raw = await bobHub.WaitForRawMessageAsync();

        Assert.Equal(sent.Id, received.Id);
        Assert.Equal(conversation.Id, received.ConversationId);
        Assert.Equal(alice.Id, received.SenderId);
        Assert.Equal("alice", received.SenderUsername);
        Assert.Equal("Hello real-time!", received.Text);

        Assert.True(raw.TryGetProperty("id", out var idProp) && idProp.GetInt64() == sent.Id);
        Assert.True(raw.TryGetProperty("conversationId", out var convProp) && convProp.GetInt64() == conversation.Id);
        Assert.True(raw.TryGetProperty("senderId", out var senderProp) && senderProp.GetInt64() == alice.Id);
        Assert.True(raw.TryGetProperty("senderUsername", out var userProp) && userProp.GetString() == "alice");
        Assert.True(raw.TryGetProperty("text", out var textProp) && textProp.GetString() == "Hello real-time!");
        Assert.True(raw.TryGetProperty("sentAt", out _));
    }

    [Fact]
    public async Task SendMessage_SenderHasSecondConnection_OtherTabAlsoReceivesIt()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);

        await using var aliceTab2 = await ChatHubClient.ConnectAsync(Factory, aliceCookie);

        // Act
        var response = await SendMessage(aliceCookie, conversation.Id, "Synced across tabs");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // Assert
        var received = await aliceTab2.WaitForMessageAsync();
        Assert.Equal(conversation.Id, received.ConversationId);
        Assert.Equal("Synced across tabs", received.Text);
    }

    [Fact]
    public async Task SendMessage_UnrelatedUserConnected_ReceivesNothing()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var bob = await SeedUser("bob@example.com", "Sup3rSecret1!", username: "bob");
        var (carol, carolCookie) = await SeedAndSignIn("carol@example.com", "Sup3rSecret1!", username: "carol");

        var aliceBobConv = await SeedConversation(alice.Id, bob.Id);
        var aliceCarolConv = await SeedConversation(alice.Id, carol.Id);

        await using var carolHub = await ChatHubClient.ConnectAsync(Factory, carolCookie);

        // Act: 1) Alice messages Bob (Carol must NOT receive this)
        var privateResp = await SendMessage(aliceCookie, aliceBobConv.Id, "Secret for Bob");
        Assert.Equal(HttpStatusCode.Created, privateResp.StatusCode);

        // 2) Sentinel: Alice messages Carol directly — Carol's very first event must be the sentinel
        var sentinelResp = await SendMessage(aliceCookie, aliceCarolConv.Id, "Sentinel for Carol");
        Assert.Equal(HttpStatusCode.Created, sentinelResp.StatusCode);

        // Assert
        var firstForCarol = await carolHub.WaitForMessageAsync();
        Assert.Equal(aliceCarolConv.Id, firstForCarol.ConversationId);
        Assert.Equal("Sentinel for Carol", firstForCarol.Text);
    }

    [Fact]
    public async Task SendMessage_RecipientOffline_MessageStillPersistedAndAvailableViaAfterCursor()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var initial = await SeedMessage(conversation.Id, alice.Id, "Before disconnect", DateTimeOffset.UtcNow.AddMinutes(-2));

        // Act: Bob is offline (no HubConnection)
        var offlineResp = await SendMessage(aliceCookie, conversation.Id, "Sent while Bob offline");
        Assert.Equal(HttpStatusCode.Created, offlineResp.StatusCode);

        // Bob comes back online and catches up via REST after cursor
        var catchUpRequest = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/conversations/{conversation.Id}/messages?after={initial.Id}")
        {
            Headers = { { "Cookie", bobCookie } }
        };
        var catchUpResponse = await Client.SendAsync(catchUpRequest);

        // Assert
        Assert.Equal(HttpStatusCode.OK, catchUpResponse.StatusCode);
        var missed = await catchUpResponse.Content.ReadFromJsonAsync<List<MessageResponse>>();
        Assert.NotNull(missed);
        Assert.Single(missed);
        Assert.Equal("Sent while Bob offline", missed[0].Text);
    }

    [Fact]
    public async Task MarkAsRead_OtherParticipantReceivesConversationRead()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        await SeedMessage(conversation.Id, alice.Id, "Did you see this?");

        await using var aliceHub = await ChatHubClient.ConnectAsync(Factory, aliceCookie);

        // Act: Bob marks conversation as read
        var readRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{conversation.Id}/read")
        {
            Headers = { { "Cookie", bobCookie } }
        };
        var readResponse = await Client.SendAsync(readRequest);
        Assert.Equal(HttpStatusCode.NoContent, readResponse.StatusCode);

        // Assert: Alice receives ConversationRead receipt
        var receipt = await aliceHub.WaitForReadReceiptAsync();
        Assert.Equal(conversation.Id, receipt.ConversationId);
        Assert.Equal(bob.Id, receipt.ReaderId);
        Assert.True(receipt.ReadAt <= DateTimeOffset.UtcNow.AddSeconds(5));
    }

    [Fact]
    public async Task MarkAsRead_WhenNoUnreadMessages_Returns204AndDoesNotEmitConversationRead()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var (carol, carolCookie) = await SeedAndSignIn("carol@example.com", "Sup3rSecret1!", username: "carol");

        var aliceBobConv = await SeedConversation(alice.Id, bob.Id);
        var aliceCarolConv = await SeedConversation(alice.Id, carol.Id);
        await SeedMessage(aliceCarolConv.Id, alice.Id, "Sentinel message for Carol");

        await using var aliceHub = await ChatHubClient.ConnectAsync(Factory, aliceCookie);

        // Act 1: Bob marks conversation read when there are no unread messages from Alice
        var emptyReadResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{aliceBobConv.Id}/read")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.NoContent, emptyReadResp.StatusCode);

        // Act 2: Sentinel — Carol marks her unread message read; Alice's very first receipt must be from Carol
        var sentinelReadResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{aliceCarolConv.Id}/read")
        {
            Headers = { { "Cookie", carolCookie } }
        });
        Assert.Equal(HttpStatusCode.NoContent, sentinelReadResp.StatusCode);

        // Assert
        var firstReceipt = await aliceHub.WaitForReadReceiptAsync();
        Assert.Equal(aliceCarolConv.Id, firstReceipt.ConversationId);
        Assert.Equal(carol.Id, firstReceipt.ReaderId);
    }

    [Fact]
    public async Task EditMessage_RecipientAndSenderSecondTabReceiveMessageEdited()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var seeded = await SeedMessage(conversation.Id, alice.Id, "Typo here");

        await using var bobHub = await ChatHubClient.ConnectAsync(Factory, bobCookie);
        await using var aliceTab2 = await ChatHubClient.ConnectAsync(Factory, aliceCookie);

        // Act
        var response = await EditMessage(aliceCookie, conversation.Id, seeded.Id, "Fixed text");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<MessageResponse>();
        Assert.NotNull(updated);

        // Assert
        var bobEvent = await bobHub.WaitForEditedMessageAsync();
        var aliceEvent = await aliceTab2.WaitForEditedMessageAsync();

        foreach (var evt in new[] { bobEvent, aliceEvent })
        {
            Assert.Equal(seeded.Id, evt.Id);
            Assert.Equal(conversation.Id, evt.ConversationId);
            Assert.Equal(alice.Id, evt.SenderId);
            Assert.Equal("alice", evt.SenderUsername);
            Assert.Equal("Fixed text", evt.Text);
            Assert.NotNull(evt.EditedAt);
        }
    }

    [Fact]
    public async Task EditMessage_UnchangedText_DoesNotEmitMessageEdited()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var first = await SeedMessage(conversation.Id, alice.Id, "Keep me");
        var second = await SeedMessage(conversation.Id, alice.Id, "Sentinel before");

        await using var bobHub = await ChatHubClient.ConnectAsync(Factory, bobCookie);

        // Act 1: No-op edit on first message (must NOT emit MessageEdited)
        var noopResp = await EditMessage(aliceCookie, conversation.Id, first.Id, "  Keep me  ");
        Assert.Equal(HttpStatusCode.OK, noopResp.StatusCode);

        // Act 2: Sentinel real edit on second message — Bob's very first event must be the sentinel
        var sentinelResp = await EditMessage(aliceCookie, conversation.Id, second.Id, "Sentinel after");
        Assert.Equal(HttpStatusCode.OK, sentinelResp.StatusCode);

        // Assert
        var firstEvent = await bobHub.WaitForEditedMessageAsync();
        Assert.Equal(second.Id, firstEvent.Id);
        Assert.Equal("Sentinel after", firstEvent.Text);
    }

    [Fact]
    public async Task DeleteMessage_RecipientAndSenderSecondTabReceiveMessageDeletedWithNewLastMessage()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var first = await SeedMessage(conversation.Id, alice.Id, "Keep this one", DateTimeOffset.UtcNow.AddMinutes(-5));
        var second = await SeedMessage(conversation.Id, alice.Id, "Delete this one", DateTimeOffset.UtcNow.AddMinutes(-1));

        await using var bobHub = await ChatHubClient.ConnectAsync(Factory, bobCookie);
        await using var aliceTab2 = await ChatHubClient.ConnectAsync(Factory, aliceCookie);

        // Act
        var response = await DeleteMessage(aliceCookie, conversation.Id, second.Id);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // Assert
        var bobEvent = await bobHub.WaitForDeletedMessageAsync();
        var aliceEvent = await aliceTab2.WaitForDeletedMessageAsync();

        foreach (var evt in new[] { bobEvent, aliceEvent })
        {
            Assert.Equal(conversation.Id, evt.ConversationId);
            Assert.Equal(second.Id, evt.MessageId);
            Assert.Equal(alice.Id, evt.SenderId);
            Assert.True(evt.WasUnread);
            Assert.NotNull(evt.NewLastMessage);
            Assert.Equal(first.Id, evt.NewLastMessage.Id);
            Assert.Equal("Keep this one", evt.NewLastMessage.Text);
        }
    }

    [Fact]
    public async Task DeleteMessage_OnlyMessage_ReceivesMessageDeletedWithNullNewLastMessage()
    {
        // Arrange
        var (alice, aliceCookie) = await SeedAndSignIn("alice@example.com", "Sup3rSecret1!", username: "alice");
        var (bob, bobCookie) = await SeedAndSignIn("bob@example.com", "Sup3rSecret1!", username: "bob");
        var conversation = await SeedConversation(alice.Id, bob.Id);
        var onlyMsg = await SeedMessage(conversation.Id, alice.Id, "Soon gone");

        // Mark read first so WasUnread is false
        var readResp = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{conversation.Id}/read")
        {
            Headers = { { "Cookie", bobCookie } }
        });
        Assert.Equal(HttpStatusCode.NoContent, readResp.StatusCode);

        await using var bobHub = await ChatHubClient.ConnectAsync(Factory, bobCookie);

        // Act
        var response = await DeleteMessage(aliceCookie, conversation.Id, onlyMsg.Id);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // Assert
        var evt = await bobHub.WaitForDeletedMessageAsync();
        Assert.Equal(conversation.Id, evt.ConversationId);
        Assert.Equal(onlyMsg.Id, evt.MessageId);
        Assert.Equal(alice.Id, evt.SenderId);
        Assert.False(evt.WasUnread);
        Assert.Null(evt.NewLastMessage);
    }

    private Task<HttpResponseMessage> SendMessage(string cookie, long conversationId, string text)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/conversations/{conversationId}/messages")
        {
            Content = JsonContent.Create(new SendMessageRequest { Text = text }),
            Headers = { { "Cookie", cookie } }
        };
        return Client.SendAsync(request);
    }

    private Task<HttpResponseMessage> EditMessage(string cookie, long conversationId, long messageId, string text)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/conversations/{conversationId}/messages/{messageId}")
        {
            Content = JsonContent.Create(new EditMessageRequest { Text = text }),
            Headers = { { "Cookie", cookie } }
        };
        return Client.SendAsync(request);
    }

    private Task<HttpResponseMessage> DeleteMessage(string cookie, long conversationId, long messageId)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/conversations/{conversationId}/messages/{messageId}")
        {
            Headers = { { "Cookie", cookie } }
        };
        return Client.SendAsync(request);
    }
}