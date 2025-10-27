using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using System.Security.Claims;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CommentsController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<CommentsController> _logger;

    public CommentsController(ApplicationDbContext context, ILogger<CommentsController> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Get all comments for a listing (nested structure)
    /// </summary>
    [HttpGet("listing/{listingId}")]
    public async Task<ActionResult<GetCommentsResponse>> GetCommentsByListing(Guid listingId)
    {
        try
        {
            // Get current user ID if authenticated
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            Guid? currentUserId = null;
            if (!string.IsNullOrEmpty(userIdClaim))
            {
                Guid.TryParse(userIdClaim, out var userId);
                currentUserId = userId;
            }

            // Check if user is admin/staff
            var isAdminOrStaff = User.IsInRole("Admin") || User.IsInRole("Staff");

            // Get all comments for this listing (not deleted)
            var comments = await _context.Comments
                .Include(c => c.User)
                    .ThenInclude(u => u.Profile)
                .Where(c => c.ListingId == listingId && c.ParentCommentId == null) // Only top-level comments
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync();

            // Build nested comment tree
            var commentDtos = await BuildCommentTree(comments, currentUserId, isAdminOrStaff);

            return Ok(new GetCommentsResponse
            {
                Comments = commentDtos,
                TotalCount = commentDtos.Count
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting comments for listing {ListingId}", listingId);
            return StatusCode(500, new { message = "Lỗi khi tải bình luận" });
        }
    }

    /// <summary>
    /// Create a new comment or reply
    /// </summary>
    [HttpPost]
    [Authorize]
    public async Task<ActionResult<CommentResponse>> CreateComment([FromBody] CreateCommentRequest request)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new CommentResponse
                {
                    Success = false,
                    Message = "Không thể xác định người dùng"
                });
            }

            // Validate content
            if (string.IsNullOrWhiteSpace(request.Content) || request.Content.Length > 2000)
            {
                return BadRequest(new CommentResponse
                {
                    Success = false,
                    Message = "Nội dung bình luận không hợp lệ (1-2000 ký tự)"
                });
            }

            // Check if listing exists
            var listing = await _context.Listings.FindAsync(request.ListingId);
            if (listing == null)
            {
                return NotFound(new CommentResponse
                {
                    Success = false,
                    Message = "Không tìm thấy bài đăng"
                });
            }

            // If replying to a comment, check if parent exists
            string commentContent = request.Content.Trim();
            if (request.ParentCommentId.HasValue)
            {
                var parentComment = await _context.Comments
                    .FirstOrDefaultAsync(c => c.Id == request.ParentCommentId.Value);
                    
                if (parentComment == null || parentComment.ListingId != request.ListingId)
                {
                    return BadRequest(new CommentResponse
                    {
                        Success = false,
                        Message = "Bình luận gốc không tồn tại"
                    });
                }
                
                // No longer prepending @username - user can mention manually if they want
            }

            // Create new comment
            var comment = new Comment
            {
                ListingId = request.ListingId,
                UserId = userId,
                ParentCommentId = request.ParentCommentId,
                Content = commentContent,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.Comments.Add(comment);
            await _context.SaveChangesAsync();

            // Load user info for response
            await _context.Entry(comment).Reference(c => c.User).LoadAsync();
            if (comment.User != null)
            {
                await _context.Entry(comment.User).Reference(u => u.Profile).LoadAsync();
            }

            // Send notifications
            if (request.ParentCommentId.HasValue)
            {
                // This is a reply - notify the parent comment owner
                var parentComment = await _context.Comments
                    .Include(c => c.User)
                    .FirstOrDefaultAsync(c => c.Id == request.ParentCommentId.Value);
                    
                if (parentComment != null && parentComment.UserId != userId)
                {
                    var notification = new Notification
                    {
                        UserId = parentComment.UserId,
                        Type = "comment",
                        Title = "Trả lời bình luận",
                        Message = $"{comment.User?.FullName ?? "Ai đó"} đã trả lời bình luận của bạn trên bài đăng '{listing.Title}'",
                        RelatedType = "listing",
                        RelatedId = listing.Id,
                        ActionUrl = $"/listings/{listing.Id}",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.Notifications.Add(notification);
                }
            }
            else
            {
                // This is a top-level comment - notify the listing owner
                if (listing.UserId.HasValue && listing.UserId.Value != userId)
                {
                    var notification = new Notification
                    {
                        UserId = listing.UserId.Value,
                        Type = "comment",
                        Title = "Bình luận mới",
                        Message = $"{comment.User?.FullName ?? "Ai đó"} đã bình luận trên bài đăng '{listing.Title}' của bạn",
                        RelatedType = "listing",
                        RelatedId = listing.Id,
                        ActionUrl = $"/listings/{listing.Id}",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.Notifications.Add(notification);
                }
            }
            
            await _context.SaveChangesAsync();

            var commentDto = MapToCommentDto(comment, userId, false);

            return Ok(new CommentResponse
            {
                Success = true,
                Message = "Đã thêm bình luận",
                Comment = commentDto
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating comment");
            return StatusCode(500, new CommentResponse
            {
                Success = false,
                Message = "Lỗi khi thêm bình luận"
            });
        }
    }

    // Edit functionality removed - users can only delete comments

    /// <summary>
    /// Delete a comment (soft delete - owner or admin/staff)
    /// </summary>
    [HttpDelete("{commentId}")]
    [Authorize]
    public async Task<ActionResult<CommentResponse>> DeleteComment(Guid commentId)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new CommentResponse
                {
                    Success = false,
                    Message = "Không thể xác định người dùng"
                });
            }

            var comment = await _context.Comments.FindAsync(commentId);
            if (comment == null)
            {
                return NotFound(new CommentResponse
                {
                    Success = false,
                    Message = "Không tìm thấy bình luận"
                });
            }

            var isAdminOrStaff = User.IsInRole("Admin") || User.IsInRole("Staff");

            // Only owner or admin/staff can delete
            if (comment.UserId != userId && !isAdminOrStaff)
            {
                return Forbid();
            }

            // Soft delete
            comment.DeletedAt = DateTime.UtcNow;
            comment.Content = "[Đã xóa]";

            await _context.SaveChangesAsync();

            return Ok(new CommentResponse
            {
                Success = true,
                Message = "Đã xóa bình luận"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting comment");
            return StatusCode(500, new CommentResponse
            {
                Success = false,
                Message = "Lỗi khi xóa bình luận"
            });
        }
    }

    // ===== Helper Methods =====

    private async Task<List<CommentDto>> BuildCommentTree(List<Comment> comments, Guid? currentUserId, bool isAdminOrStaff)
    {
        var commentDtos = new List<CommentDto>();

        foreach (var comment in comments)
        {
            var commentDto = MapToCommentDto(comment, currentUserId, isAdminOrStaff);

            // Get replies recursively
            var replies = await _context.Comments
                .Include(c => c.User)
                    .ThenInclude(u => u.Profile)
                .Where(c => c.ParentCommentId == comment.Id)
                .OrderBy(c => c.CreatedAt)
                .ToListAsync();

            if (replies.Any())
            {
                commentDto.Replies = await BuildCommentTree(replies, currentUserId, isAdminOrStaff);
            }

            commentDtos.Add(commentDto);
        }

        return commentDtos;
    }

    private CommentDto MapToCommentDto(Comment comment, Guid? currentUserId, bool isAdminOrStaff)
    {
        var isDeleted = comment.DeletedAt.HasValue;
        var isOwner = currentUserId.HasValue && comment.UserId == currentUserId.Value;

        return new CommentDto
        {
            Id = comment.Id,
            ListingId = comment.ListingId,
            UserId = comment.UserId,
            Username = isDeleted ? "Người dùng đã xóa" : (comment.User?.FullName ?? "Ẩn danh"),
            UserAvatar = isDeleted ? null : comment.User?.Profile?.AvatarUrl,
            ParentCommentId = comment.ParentCommentId,
            Content = comment.Content,
            IsDeleted = isDeleted,
            CreatedAt = comment.CreatedAt,
            UpdatedAt = comment.UpdatedAt,
            Replies = new List<CommentDto>(),
            CanDelete = (isOwner || isAdminOrStaff) && !isDeleted
        };
    }
}

