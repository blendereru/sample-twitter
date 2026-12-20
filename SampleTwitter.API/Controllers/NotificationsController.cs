using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.DTOs.ResponseDTOs;
using SampleTwitter.API.Results;

namespace SampleTwitter.API.Controllers;

[Tags("Notifications")]
[Route("api/notifications")]
[ApiController]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly INotificationService _notificationService;

    public NotificationsController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    /// <summary>
    /// Returns cursor-paginated notifications for the authenticated user.
    /// </summary>
    /// <param name="before">Optional cursor notification ID to fetch older notifications (returned newest-first).</param>
    /// <param name="after">Optional cursor notification ID to catch up on newer notifications (returned oldest-first).</param>
    /// <param name="limit">Maximum number of notifications to return (clamped between 1 and 50; default 30).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">Notifications returned successfully.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] long? before = null,
        [FromQuery] long? after = null,
        [FromQuery] int limit = 30,
        CancellationToken ct = default)
    {
        var currentUserId = GetCurrentUserId();

        var results = await _notificationService.GetNotifications(currentUserId, before, after, limit, ct);
        var response = results.Select(ToResponse).ToList();

        return Ok(response);
    }

    /// <summary>
    /// Returns the number of unread notifications for the authenticated user.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="200">Unread notification count returned successfully.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpGet("unread-count")]
    [ProducesResponseType(typeof(NotificationUnreadCountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetUnreadCount(CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        var unreadCount = await _notificationService.GetUnreadCount(currentUserId, ct);

        return Ok(new NotificationUnreadCountResponse(unreadCount));
    }

    /// <summary>
    /// Marks all unread notifications as read for the authenticated user and syncs across connected sessions.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="204">All unread notifications were marked as read.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="500">An unexpected error occurred while processing the request.</response>
    [HttpPost("read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();

        await _notificationService.MarkAllAsRead(currentUserId, ct);

        return NoContent();
    }

    /// <summary>
    /// Marks a single notification as read for the authenticated user and syncs across connected sessions.
    /// </summary>
    /// <param name="id">The ID of the notification to mark as read.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <response code="204">The notification was marked as read.</response>
    /// <response code="401">The request is not authenticated (no valid auth cookie).</response>
    /// <response code="403">The notification belongs to another user.</response>
    /// <response code="404">No notification exists with the given ID.</response>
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

        await _notificationService.MarkAsRead(id, currentUserId, ct);

        return NoContent();
    }

    private static NotificationResponse ToResponse(NotificationResult n) =>
        new(
            n.Id,
            n.Type,
            new NotificationActorDto(n.Actor.Id, n.Actor.Username, n.Actor.ImageUrl),
            new NotificationPostSnippetDto(n.TargetPost.Id, n.TargetPost.Text, n.TargetPost.ImageUrl),
            n.SourcePost is null
                ? null
                : new NotificationPostSnippetDto(n.SourcePost.Id, n.SourcePost.Text, n.SourcePost.ImageUrl),
            n.CreatedAt,
            n.ReadAt);

    private long GetCurrentUserId()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return long.Parse(userIdClaim!);
    }
}