using Microsoft.EntityFrameworkCore;
using Npgsql;
using SampleTwitter.API.Abstractions;
using SampleTwitter.API.Data;
using SampleTwitter.API.DTOs.RequestDTOs;
using SampleTwitter.API.Exceptions;
using SampleTwitter.API.Models;
using SampleTwitter.API.Results;

namespace SampleTwitter.API.Services;

public class PostService : IPostService
{
    private readonly ApplicationContext _applicationContext;
    private readonly INotificationService _notificationService;
    private readonly ILogger<PostService> _logger;

    public PostService(
        ApplicationContext applicationContext,
        INotificationService notificationService,
        ILogger<PostService> logger)
    {
        _applicationContext = applicationContext;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task<CreatePostResult> Create(CreatePostRequest request, long userId, CancellationToken ct = default)
    {
        var post = Post.Create(userId, request.Text, request.ImageUrl, request.ReplyId, quoteId: request.QuoteId);

        long? parentAuthorId = null;
        if (post.ReplyId is not null)
        {
            parentAuthorId = await _applicationContext.Posts
                .Where(p => p.Id == post.ReplyId)
                .Select(p => (long?)p.UserId)
                .SingleOrDefaultAsync(ct);

            if (parentAuthorId is null)
            {
                _logger.LogWarning("Reply target post {ReplyId} not found", post.ReplyId);
                throw new PostNotFoundException($"Post with id {post.ReplyId} was not found.");
            }
        }

        long? quotedAuthorId = null;
        if (post.QuoteId is not null)
        {
            quotedAuthorId = await _applicationContext.Posts
                .Where(p => p.Id == post.QuoteId)
                .Select(p => (long?)p.UserId)
                .SingleOrDefaultAsync(ct);

            if (quotedAuthorId is null)
            {
                _logger.LogWarning("Quoted target post {QuoteId} not found", post.QuoteId);
                throw new PostNotFoundException($"Post with id {post.QuoteId} was not found.");
            }
        }

        _applicationContext.Posts.Add(post);
        await _applicationContext.SaveChangesAsync(ct);

        _logger.LogInformation("Post {PostId} created by user {UserId}", post.Id, userId);

        if (post.ReplyId is not null && parentAuthorId.HasValue)
        {
            await _notificationService.NotifyReply(parentAuthorId.Value, userId, post.ReplyId.Value, post.Id, ct);
        }

        if (post.QuoteId is not null && quotedAuthorId.HasValue)
        {
            await _notificationService.NotifyQuote(quotedAuthorId.Value, userId, post.QuoteId.Value, post.Id, ct);
        }

        return new CreatePostResult(
            post.Id,
            post.Text,
            post.ImageUrl,
            post.ReplyId,
            post.UserId,
            post.CreatedAt,
            post.QuoteId);
    }

    public async Task<EditPostResult> Edit(long postId, EditPostRequest request, long userId, CancellationToken ct = default)
    {
        var post = await _applicationContext.Posts
            .SingleOrDefaultAsync(p => p.Id == postId, ct);

        if (post is null)
        {
            _logger.LogWarning("Edit failed — post {PostId} not found", postId);
            throw new PostNotFoundException($"Post with id {postId} was not found.");
        }

        post.Edit(userId, request.Text, request.ImageUrl);

        await _applicationContext.SaveChangesAsync(ct);

        _logger.LogInformation("Post {PostId} edited by user {UserId}", post.Id, userId);

        return new EditPostResult(
            post.Id,
            post.Text,
            post.ImageUrl,
            post.UpdatedAt);
    }

    public async Task<ProfilePostFeedResult> GetPosts(long userId, long? viewerUserId = null, CancellationToken ct = default)
    {
        var user = await _applicationContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
        {
            _logger.LogWarning("Profile feed requested for non-existent user {UserId}", userId);
            throw new UserNotFoundException($"User with id {userId} was not found.");
        }

        var posts = await _applicationContext.Posts
            .Where(p => p.UserId == user.Id && p.ReplyId == null)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Select(p => new PostFeedItemResult(
                    p.Id,
                    p.Text,
                    p.ImageUrl,
                    p.CreatedAt,
                    p.UpdatedAt,
                    p.Reposts.Count,
                    p.Replies.Count,
                    viewerUserId.HasValue && p.Bookmarks.Any(b => b.UserId == viewerUserId.Value),
                    viewerUserId.HasValue && p.Reposts.Any(r => r.UserId == viewerUserId.Value),
                    p.QuoteId,
                    p.Quote == null
                        ? null
                        : new QuotedPostResult(
                            p.Quote.Id,
                            p.Quote.Text,
                            p.Quote.ImageUrl,
                            p.Quote.CreatedAt,
                            p.Quote.UpdatedAt,
                            new PostAuthorResult(p.Quote.UserId, p.Quote.User.Username))))
            .ToListAsync(ct);

        return new ProfilePostFeedResult(posts, new PostAuthorResult(user.Id, user.Username));
    }

    public async Task Delete(long postId, long userId, CancellationToken ct = default)
    {
        var post = await _applicationContext.Posts
            .SingleOrDefaultAsync(p => p.Id == postId, ct);

        if (post is null)
        {
            _logger.LogWarning("Delete failed — post {PostId} not found", postId);
            throw new PostNotFoundException($"Post with id {postId} was not found.");
        }

        post.Delete(userId);

        await _applicationContext.SaveChangesAsync(ct);

        _logger.LogInformation("Post {PostId} deleted by user {UserId}", post.Id, userId);

        await _notificationService.RemoveNotificationsForPost(post.Id, ct);
    }

    public async Task<RepostResult> Repost(long postId, long userId, CancellationToken ct = default)
    {
        var post = await _applicationContext.Posts
            .SingleOrDefaultAsync(p => p.Id == postId, ct);

        if (post is null)
        {
            _logger.LogWarning("Repost failed — post {PostId} not found", postId);
            throw new PostNotFoundException($"Post with id {postId} was not found.");
        }

        var userExists = await _applicationContext.Users
            .AnyAsync(u => u.Id == userId, ct);

        if (!userExists)
        {
            _logger.LogWarning("Repost failed — user {UserId} not found", userId);
            throw new UserNotFoundException($"User with id {userId} was not found.");
        }

        var alreadyReposted = await _applicationContext.Reposts
            .AnyAsync(r => r.PostId == postId && r.UserId == userId, ct);

        if (alreadyReposted)
        {
            _logger.LogWarning("Repost failed — user {UserId} has already reposted post {PostId}", userId, postId);
            throw new AlreadyRepostedException($"User {userId} has already reposted post {postId}.");
        }

        var repost = Models.Repost.Create(postId, userId);

        _applicationContext.Reposts.Add(repost);

        try
        {
            await _applicationContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            _logger.LogWarning(ex, "Race condition: duplicate repost attempt detected during save for post {PostId} by user {UserId}", postId, userId);
            throw new AlreadyRepostedException($"User {userId} has already reposted post {postId} (race condition).");
        }

        _logger.LogInformation("Post {PostId} reposted by user {UserId}", postId, userId);

        await _notificationService.NotifyRepost(post.UserId, userId, post.Id, ct);

        return new RepostResult(repost.PostId, repost.UserId, repost.CreatedAt);
    }

    public async Task UndoRepost(long postId, long userId, CancellationToken ct = default)
    {
        var repost = await _applicationContext.Reposts
            .SingleOrDefaultAsync(r => r.PostId == postId && r.UserId == userId, ct);

        if(repost is null)
        {
            _logger.LogWarning(
                "Undo repost failed - post {PostId} not found or user {UserId} hasn't reposted this post.", postId, userId);
            throw new RepostNotFoundException($"Repost for post {postId} by user {userId} was not found.");
        }

        _applicationContext.Reposts.Remove(repost);
        await _applicationContext.SaveChangesAsync(ct);

        _logger.LogInformation("Repost for post {PostId} by user {UserId} undone", postId, userId);

        await _notificationService.RemoveRepostNotification(userId, postId, ct);
    }

    public async Task<List<RepostFeedResult>> GetRepostFeed(long userId, long? viewerUserId = null, CancellationToken ct = default)
    {
        if (!await _applicationContext.Users.AnyAsync(u => u.Id == userId, ct))
        {
            _logger.LogWarning("Repost feed requested for non-existent user {UserId}", userId);
            throw new UserNotFoundException($"User with id {userId} was not found.");
        }

        return await _applicationContext.Reposts
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.PostId)
            .Select(r => new RepostFeedResult(
                r.Post.Id,
                r.Post.Text,
                r.Post.ImageUrl,
                r.Post.CreatedAt,
                r.Post.UpdatedAt,
                new PostAuthorResult(r.Post.UserId, r.Post.User.Username),
                r.Post.ReplyId,
                r.Post.Reposts.Count,
                r.Post.Replies.Count,
                viewerUserId.HasValue && r.Post.Bookmarks.Any(b => b.UserId == viewerUserId.Value),
                viewerUserId.HasValue && r.Post.Reposts.Any(rep => rep.UserId == viewerUserId.Value),
                r.Post.Reply == null
                    ? null
                    : new PostAuthorResult(r.Post.Reply.UserId, r.Post.Reply.User.Username),
                r.Post.QuoteId,
                r.Post.Quote == null
                    ? null
                    : new QuotedPostResult(
                        r.Post.Quote.Id,
                        r.Post.Quote.Text,
                        r.Post.Quote.ImageUrl,
                        r.Post.Quote.CreatedAt,
                        r.Post.Quote.UpdatedAt,
                        new PostAuthorResult(r.Post.Quote.UserId, r.Post.Quote.User.Username))))
            .ToListAsync(ct);
    }

    public async Task<PostResult> GetById(long id, long? viewerUserId = null, CancellationToken ct = default)
    {
        var post = await _applicationContext.Posts
            .Where(p => p.Id == id)
            .Select(p => new PostResult(
                p.Id,
                p.Text,
                p.ImageUrl,
                p.CreatedAt,
                p.UpdatedAt,
                new PostAuthorResult(p.User.Id, p.User.Username),
                p.ReplyId,
                p.Reposts.Count,
                p.Replies.Count,
                viewerUserId.HasValue && p.Bookmarks.Any(b => b.UserId == viewerUserId.Value),
                viewerUserId.HasValue && p.Reposts.Any(r => r.UserId == viewerUserId.Value),
                p.Reply == null
                    ? null
                    : new PostAuthorResult(p.Reply.UserId, p.Reply.User.Username),
                p.QuoteId,
                p.Quote == null
                    ? null
                    : new QuotedPostResult(
                        p.Quote.Id,
                        p.Quote.Text,
                        p.Quote.ImageUrl,
                        p.Quote.CreatedAt,
                        p.Quote.UpdatedAt,
                        new PostAuthorResult(p.Quote.UserId, p.Quote.User.Username))))
            .SingleOrDefaultAsync(ct);

        if (post is null)
        {
            _logger.LogWarning("Post {PostId} not found", id);
            throw new PostNotFoundException($"Post with id {id} was not found.");
        }

        return post;
    }

    public async Task<ProfileReplyFeedResult> GetProfileReplies(long userId, long? viewerUserId = null, CancellationToken ct = default)
    {
        var user = await _applicationContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, ct);

        if(user is null)
        {
            _logger.LogWarning("Replies feed requested for non-existent user {UserId}", userId);
            throw new UserNotFoundException($"User with id {userId} was not found.");
        }

        var repliesFeed = await _applicationContext.Posts
            .Where(p => p.UserId == userId && p.ReplyId != null)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Select(p => new ReplyPostResult(
                p.Id,
                p.Text,
                p.ImageUrl,
                p.CreatedAt,
                p.UpdatedAt,
                p.Reply == null
                    ? null
                    : new PostResult(
                        p.Reply.Id,
                        p.Reply.Text,
                        p.Reply.ImageUrl,
                        p.Reply.CreatedAt,
                        p.Reply.UpdatedAt,
                        new PostAuthorResult(p.Reply.UserId, p.Reply.User.Username),
                        p.Reply.ReplyId,
                        p.Reply.Reposts.Count,
                        p.Reply.Replies.Count,
                        viewerUserId.HasValue && p.Reply.Bookmarks.Any(b => b.UserId == viewerUserId.Value),
                        viewerUserId.HasValue && p.Reply.Reposts.Any(r => r.UserId == viewerUserId.Value),
                        p.Reply.Reply == null
                            ? null
                            : new PostAuthorResult(p.Reply.Reply.UserId, p.Reply.Reply.User.Username),
                        p.Reply.QuoteId,
                        p.Reply.Quote == null
                            ? null
                            : new QuotedPostResult(
                                p.Reply.Quote.Id,
                                p.Reply.Quote.Text,
                                p.Reply.Quote.ImageUrl,
                                p.Reply.Quote.CreatedAt,
                                p.Reply.Quote.UpdatedAt,
                                new PostAuthorResult(p.Reply.Quote.UserId, p.Reply.Quote.User.Username))),
                p.Reposts.Count,
                p.Replies.Count,
                viewerUserId.HasValue && p.Bookmarks.Any(b => b.UserId == viewerUserId.Value),
                viewerUserId.HasValue && p.Reposts.Any(r => r.UserId == viewerUserId.Value),
                p.QuoteId,
                p.Quote == null
                    ? null
                    : new QuotedPostResult(
                        p.Quote.Id,
                        p.Quote.Text,
                        p.Quote.ImageUrl,
                        p.Quote.CreatedAt,
                        p.Quote.UpdatedAt,
                        new PostAuthorResult(p.Quote.UserId, p.Quote.User.Username))))
            .ToListAsync(ct);

        return new ProfileReplyFeedResult(repliesFeed, new PostAuthorResult(user.Id, user.Username));
    }

    public async Task<List<ReplyFeedResult>> GetReplies(long postId, long? viewerUserId = null, CancellationToken ct = default)
    {
        var postExists = await _applicationContext.Posts
            .AnyAsync(p => p.Id == postId, ct);
        if (!postExists)
        {
            _logger.LogWarning("Replies requested for non-existent post {PostId}", postId);
            throw new PostNotFoundException($"Post with id {postId} was not found.");
        }

        return await _applicationContext.Posts
            .Where(p => p.ReplyId == postId)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Select(p => new ReplyFeedResult(
                p.Id,
                p.Text,
                p.ImageUrl,
                p.CreatedAt,
                p.UpdatedAt,
                new PostAuthorResult(p.UserId, p.User.Username),
                p.Reposts.Count,
                p.Replies.Count,
                viewerUserId.HasValue && p.Bookmarks.Any(b => b.UserId == viewerUserId.Value),
                viewerUserId.HasValue && p.Reposts.Any(r => r.UserId == viewerUserId.Value),
                p.QuoteId,
                p.Quote == null
                    ? null
                    : new QuotedPostResult(
                        p.Quote.Id,
                        p.Quote.Text,
                        p.Quote.ImageUrl,
                        p.Quote.CreatedAt,
                        p.Quote.UpdatedAt,
                        new PostAuthorResult(p.Quote.UserId, p.Quote.User.Username))))
            .ToListAsync(ct);
    }

    public async Task<BookmarkResult> Bookmark(long postId, long userId, CancellationToken ct = default)
    {
        var post = await _applicationContext.Posts
            .SingleOrDefaultAsync(p => p.Id == postId, ct);

        if (post is null)
        {
            _logger.LogWarning("Bookmark failed — post {PostId} not found", postId);
            throw new PostNotFoundException($"Post with id {postId} was not found.");
        }

        var userExists = await _applicationContext.Users
            .AnyAsync(u => u.Id == userId, ct);

        if (!userExists)
        {
            _logger.LogWarning("Bookmark failed — user {UserId} not found", userId);
            throw new UserNotFoundException($"User with id {userId} was not found.");
        }

        var alreadyBookmarked = await _applicationContext.Bookmarks
            .AnyAsync(b => b.PostId == postId && b.UserId == userId, ct);

        if (alreadyBookmarked)
        {
            _logger.LogWarning("Bookmark failed — user {UserId} has already bookmarked post {PostId}", userId, postId);
            throw new AlreadyBookmarkedException($"User {userId} has already bookmarked post {postId}.");
        }

        var bookmark = Models.Bookmark.Create(postId, userId);

        _applicationContext.Bookmarks.Add(bookmark);

        try
        {
            await _applicationContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            _logger.LogWarning(ex, "Race condition: duplicate bookmark attempt detected during save for post {PostId} by user {UserId}", postId, userId);
            throw new AlreadyBookmarkedException($"User {userId} has already bookmarked post {postId} (race condition).");
        }

        _logger.LogInformation("Post {PostId} bookmarked by user {UserId}", postId, userId);

        return new BookmarkResult(bookmark.PostId, bookmark.UserId, bookmark.CreatedAt);
    }

    public async Task UndoBookmark(long postId, long userId, CancellationToken ct = default)
    {
        var bookmark = await _applicationContext.Bookmarks
            .SingleOrDefaultAsync(b => b.PostId == postId && b.UserId == userId, ct);

        if (bookmark is null)
        {
            _logger.LogWarning(
                "Undo bookmark failed - post {PostId} not found or user {UserId} hasn't bookmarked this post.", postId, userId);
            throw new BookmarkNotFoundException($"Bookmark for post {postId} by user {userId} was not found.");
        }

        _applicationContext.Bookmarks.Remove(bookmark);
        await _applicationContext.SaveChangesAsync(ct);

        _logger.LogInformation("Bookmark for post {PostId} by user {UserId} undone", postId, userId);
    }

    public async Task<List<BookmarkFeedResult>> GetBookmarks(long userId, CancellationToken ct = default)
    {
        if (!await _applicationContext.Users.AnyAsync(u => u.Id == userId, ct))
        {
            _logger.LogWarning("Bookmarks feed requested for non-existent user {UserId}", userId);
            throw new UserNotFoundException($"User with id {userId} was not found.");
        }

        return await _applicationContext.Bookmarks
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .ThenByDescending(b => b.PostId)
            .Select(b => new BookmarkFeedResult(
                b.Post.Id,
                b.Post.Text,
                b.Post.ImageUrl,
                b.Post.CreatedAt,
                b.Post.UpdatedAt,
                new PostAuthorResult(b.Post.UserId, b.Post.User.Username),
                b.Post.ReplyId,
                b.Post.Reposts.Count,
                b.Post.Replies.Count,
                b.Post.Reposts.Any(r => r.UserId == userId),
                b.Post.Reply == null
                    ? null
                    : new PostAuthorResult(b.Post.Reply.UserId, b.Post.Reply.User.Username),
                b.Post.QuoteId,
                b.Post.Quote == null
                    ? null
                    : new QuotedPostResult(
                        b.Post.Quote.Id,
                        b.Post.Quote.Text,
                        b.Post.Quote.ImageUrl,
                        b.Post.Quote.CreatedAt,
                        b.Post.Quote.UpdatedAt,
                        new PostAuthorResult(b.Post.Quote.UserId, b.Post.Quote.User.Username))))
            .ToListAsync(ct);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        return ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation;
    }
}