using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.DTOs.ResponseDTOs;

namespace SampleTwitter.API.Controllers;

[Tags("Conversations")]
[Route("api/conversations")]
[ApiController]
[Authorize]
public class ConversationsController : ControllerBase
{
    private readonly IMessagingService _messagingService;

    public ConversationsController(IMessagingService messagingService)
    {
        _messagingService = messagingService;
    }

    /// <summary>
    /// Starts a 1:1 conversation with another user, or returns the existing conversation if one already exists.
    /// </summary>
    /// <param name="request">The request containing the ID of the recipient user.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="201">A new conversation was created successfully; returns the conversation representation.</response>
    /// <response code="200">A conversation between the two users already exists; returns the existing conversation representation.</response>
    /// <response code="400">The request failed validation (e.g. non-positive recipient ID, or attempting to start a conversation with yourself).</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="404">No user exists with the specified recipient ID.</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ConversationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ConversationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> StartConversation(StartConversationRequest request, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        var result = await _messagingService.StartConversation(currentUserId, request, ct);

        var response = new ConversationResponse(
            result.Id,
            new ConversationParticipantDto(
                result.OtherParticipant.Id,
                result.OtherParticipant.Username,
                result.OtherParticipant.ImageUrl),
            result.CreatedAt,
            result.LastMessageAt,
            LastMessage: null,
            UnreadCount: 0);

        return result.IsNew
            ? CreatedAtAction(nameof(GetMessages), new { id = result.Id }, response)
            : Ok(response);
    }

    /// <summary>
    /// Returns the authenticated user's conversation inbox ordered by the most recent activity.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">Conversation inbox returned successfully.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ConversationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetConversations(CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        var results = await _messagingService.GetConversations(currentUserId, ct);

        var response = results.Select(c => new ConversationResponse(
            c.Id,
            new ConversationParticipantDto(
                c.OtherParticipant.Id,
                c.OtherParticipant.Username,
                c.OtherParticipant.ImageUrl),
            c.CreatedAt,
            c.LastMessageAt,
            c.LastMessage is null ? null : ToMessageResponse(c.LastMessage),
            c.UnreadCount)).ToList();

        return Ok(response);
    }

    /// <summary>
    /// Returns cursor-paginated messages for a conversation. Only participants of the conversation may view its messages.
    /// </summary>
    /// <param name="id">The ID of the conversation whose messages to retrieve.</param>
    /// <param name="before">Optional cursor message ID to fetch older messages (returned newest-first).</param>
    /// <param name="after">Optional cursor message ID to catch up on newer messages (returned oldest-first).</param>
    /// <param name="limit">Maximum number of messages to return (clamped between 1 and 50; default 30).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">Messages returned successfully.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="403">The authenticated user is not a participant in this conversation.</response>
    /// <response code="404">No conversation exists with the given ID.</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpGet("{id:long}/messages")]
    [ProducesResponseType(typeof(IReadOnlyList<MessageResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetMessages(
        long id,
        [FromQuery] long? before = null,
        [FromQuery] long? after = null,
        [FromQuery] int limit = 30,
        CancellationToken ct = default)
    {
        var currentUserId = GetCurrentUserId();

        var messages = await _messagingService.GetMessages(id, currentUserId, before, after, limit, ct);

        var response = messages.Select(ToMessageResponse).ToList();

        return Ok(response);
    }

    /// <summary>
    /// Returns a single message by ID within a conversation. Only participants of the conversation may view it.
    /// </summary>
    /// <param name="id">The ID of the conversation containing the message.</param>
    /// <param name="messageId">The ID of the message to retrieve.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">Message returned successfully.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="403">The authenticated user is not a participant in this conversation.</response>
    /// <response code="404">No conversation or message exists with the given IDs.</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpGet("{id:long}/messages/{messageId:long}")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetMessage(long id, long messageId, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        var message = await _messagingService.GetMessage(id, messageId, currentUserId, ct);

        return Ok(ToMessageResponse(message));
    }

    /// <summary>
    /// Sends a message in an existing conversation and pushes a real-time notification to participants.
    /// </summary>
    /// <param name="id">The ID of the conversation to send the message in.</param>
    /// <param name="request">The message content (non-empty, up to 1000 characters).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="201">The message was sent successfully; returns the created message representation.</response>
    /// <response code="400">The request body failed validation (e.g. blank message text or exceeds 1000 characters).</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="403">The authenticated user is not a participant in this conversation.</response>
    /// <response code="404">No conversation exists with the given ID.</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpPost("{id:long}/messages")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> SendMessage(long id, SendMessageRequest request, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        var result = await _messagingService.SendMessage(id, currentUserId, request, ct);

        var response = ToMessageResponse(result);

        return CreatedAtAction(
            nameof(GetMessage),
            new { id = result.ConversationId, messageId = result.Id },
            response);
    }

    /// <summary>
    /// Edits the text of an existing message in a conversation and pushes a real-time update to participants.
    /// Only the sender of the message may edit it.
    /// </summary>
    /// <param name="id">The ID of the conversation containing the message.</param>
    /// <param name="messageId">The ID of the message to edit.</param>
    /// <param name="request">The new message content (non-empty, up to 1000 characters).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">The message was updated successfully; returns the updated message representation.</response>
    /// <response code="400">The request body failed validation (e.g. blank message text or exceeds 1000 characters).</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="403">The authenticated user is not a participant in this conversation or is not the sender of the message.</response>
    /// <response code="404">No conversation or message exists with the given IDs.</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpPut("{id:long}/messages/{messageId:long}")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> EditMessage(
        long id,
        long messageId,
        EditMessageRequest request,
        CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        var result = await _messagingService.EditMessage(id, messageId, currentUserId, request, ct);

        return Ok(ToMessageResponse(result));
    }

    /// <summary>
    /// Soft-deletes a message from a conversation so it is hidden for both participants and pushes a real-time update.
    /// Only the sender of the message may delete it.
    /// </summary>
    /// <param name="id">The ID of the conversation containing the message.</param>
    /// <param name="messageId">The ID of the message to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="204">The message was deleted successfully.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="403">The authenticated user is not a participant in this conversation or is not the sender of the message.</response>
    /// <response code="404">No conversation or message exists with the given IDs.</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpDelete("{id:long}/messages/{messageId:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> DeleteMessage(long id, long messageId, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        await _messagingService.Delete(id, messageId, currentUserId, ct);

        return NoContent();
    }

    /// <summary>
    /// Marks all unread messages in a conversation as read for the authenticated user and notifies the other participant.
    /// </summary>
    /// <param name="id">The ID of the conversation to mark as read.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="204">The conversation was marked as read successfully.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="403">The authenticated user is not a participant in this conversation.</response>
    /// <response code="404">No conversation exists with the given ID.</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpPost("{id:long}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> MarkAsRead(long id, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        await _messagingService.MarkAsRead(id, currentUserId, ct);

        return NoContent();
    }

    private static MessageResponse ToMessageResponse(Results.MessageResult m) =>
        new(
            m.Id,
            m.ConversationId,
            m.SenderId,
            m.SenderUsername,
            m.Text,
            m.SentAt,
            m.ReadAt,
            m.EditedAt);

    private long GetCurrentUserId()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return long.Parse(userIdClaim!);
    }
}