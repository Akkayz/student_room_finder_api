using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using student_room_finder_api.Services;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AiChatController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly GeminiService _geminiService;
    private readonly ILogger<AiChatController> _logger;

    public AiChatController(
        ApplicationDbContext context,
        GeminiService geminiService,
        ILogger<AiChatController> logger)
    {
        _context = context;
        _geminiService = geminiService;
        _logger = logger;
    }

    /// <summary>
    /// Start a new AI chat session
    /// </summary>
    [HttpPost("start-session")]
    public async Task<ActionResult<StartAiChatSessionResponse>> StartSession([FromBody] StartAiChatSessionRequest request)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new StartAiChatSessionResponse
                {
                    Success = false,
                    Message = "Không thể xác định người dùng"
                });
            }

            // Create new session
            var session = new AiChatSession
            {
                UserId = userId
            };

            _context.AiChatSessions.Add(session);
            await _context.SaveChangesAsync();

            string? assistantResponse = null;

            // If initial message provided, send it
            if (!string.IsNullOrWhiteSpace(request.InitialMessage))
            {
                // Save user message
                var userMessage = new AiChatMessage
                {
                    SessionId = session.Id,
                    Role = "user",
                    Content = request.InitialMessage
                };
                _context.AiChatMessages.Add(userMessage);
                await _context.SaveChangesAsync();

                // Get AI response
                assistantResponse = await _geminiService.SendMessageAsync(session.Id, request.InitialMessage);

                // Save assistant message
                var assistantMessage = new AiChatMessage
                {
                    SessionId = session.Id,
                    Role = "assistant",
                    Content = assistantResponse
                };
                _context.AiChatMessages.Add(assistantMessage);

                // Update session title from first user message
                session.Title = request.InitialMessage.Length > 50
                    ? request.InitialMessage.Substring(0, 50) + "..."
                    : request.InitialMessage;
                session.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();
            }
            else
            {
                // Send default greeting
                assistantResponse = "Xin chào! Tôi là RoomFinder Assistant, trợ lý AI của bạn. Tôi có thể giúp bạn tìm phòng trọ phù hợp. Bạn đang tìm phòng ở khu vực nào và với mức giá bao nhiêu?";
                
                var assistantMessage = new AiChatMessage
                {
                    SessionId = session.Id,
                    Role = "assistant",
                    Content = assistantResponse
                };
                _context.AiChatMessages.Add(assistantMessage);
                await _context.SaveChangesAsync();
            }

            return Ok(new StartAiChatSessionResponse
            {
                Success = true,
                Message = "Tạo phiên chat thành công",
                SessionId = session.Id,
                AssistantResponse = assistantResponse
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error starting AI chat session");
            return StatusCode(500, new StartAiChatSessionResponse
            {
                Success = false,
                Message = "Lỗi khi tạo phiên chat"
            });
        }
    }

    /// <summary>
    /// Send a message to AI
    /// </summary>
    [HttpPost("send-message")]
    public async Task<ActionResult<SendAiMessageResponse>> SendMessage([FromBody] SendAiMessageRequest request)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new SendAiMessageResponse
                {
                    Success = false,
                    Message = "Không thể xác định người dùng"
                });
            }

            // Verify session belongs to user
            var session = await _context.AiChatSessions
                .FirstOrDefaultAsync(s => s.Id == request.SessionId && s.UserId == userId);

            if (session == null)
            {
                return NotFound(new SendAiMessageResponse
                {
                    Success = false,
                    Message = "Không tìm thấy phiên chat"
                });
            }

            if (string.IsNullOrWhiteSpace(request.Message))
            {
                return BadRequest(new SendAiMessageResponse
                {
                    Success = false,
                    Message = "Tin nhắn không được để trống"
                });
            }

            // Save user message
            var userMessage = new AiChatMessage
            {
                SessionId = session.Id,
                Role = "user",
                Content = request.Message
            };
            _context.AiChatMessages.Add(userMessage);
            await _context.SaveChangesAsync();

            // Get AI response
            var assistantResponse = await _geminiService.SendMessageAsync(session.Id, request.Message);

            // Save assistant message
            var assistantMessage = new AiChatMessage
            {
                SessionId = session.Id,
                Role = "assistant",
                Content = assistantResponse
            };
            _context.AiChatMessages.Add(assistantMessage);

            // Update session
            session.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            // Extract listing IDs from response if any
            List<ListingCardDto>? suggestedListings = null;
            if (assistantResponse.Contains("\"id\":"))
            {
                suggestedListings = await ExtractListingsFromResponse(assistantResponse);
            }

            return Ok(new SendAiMessageResponse
            {
                Success = true,
                Message = "Gửi tin nhắn thành công",
                AssistantResponse = assistantResponse,
                SuggestedListings = suggestedListings
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending AI message");
            return StatusCode(500, new SendAiMessageResponse
            {
                Success = false,
                Message = "Lỗi khi gửi tin nhắn"
            });
        }
    }

    /// <summary>
    /// Get chat history for current user
    /// </summary>
    [HttpGet("history")]
    public async Task<ActionResult<GetAiChatHistoryResponse>> GetHistory()
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new GetAiChatHistoryResponse
                {
                    Success = false
                });
            }

            var sessions = await _context.AiChatSessions
                .Where(s => s.UserId == userId && s.IsActive)
                .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
                .OrderByDescending(s => s.UpdatedAt)
                .Take(10)
                .ToListAsync();

            var sessionDtos = sessions.Select(s => new AiChatSessionDto
            {
                Id = s.Id,
                Title = s.Title,
                CreatedAt = s.CreatedAt,
                UpdatedAt = s.UpdatedAt,
                IsActive = s.IsActive,
                Messages = s.Messages.Select(m => new AiChatMessageDto
                {
                    Id = m.Id,
                    Role = m.Role,
                    Content = m.Content,
                    CreatedAt = m.CreatedAt
                }).ToList()
            }).ToList();

            return Ok(new GetAiChatHistoryResponse
            {
                Success = true,
                Sessions = sessionDtos
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting AI chat history");
            return StatusCode(500, new GetAiChatHistoryResponse
            {
                Success = false
            });
        }
    }

    /// <summary>
    /// Get a specific session
    /// </summary>
    [HttpGet("session/{sessionId}")]
    public async Task<ActionResult<AiChatSessionDto>> GetSession(Guid sessionId)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized();
            }

            var session = await _context.AiChatSessions
                .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
                .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId);

            if (session == null)
            {
                return NotFound(new { message = "Không tìm thấy phiên chat" });
            }

            var sessionDto = new AiChatSessionDto
            {
                Id = session.Id,
                Title = session.Title,
                CreatedAt = session.CreatedAt,
                UpdatedAt = session.UpdatedAt,
                IsActive = session.IsActive,
                Messages = session.Messages.Select(m => new AiChatMessageDto
                {
                    Id = m.Id,
                    Role = m.Role,
                    Content = m.Content,
                    CreatedAt = m.CreatedAt
                }).ToList()
            };

            return Ok(sessionDto);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting AI chat session");
            return StatusCode(500, new { message = "Lỗi khi lấy phiên chat" });
        }
    }

    /// <summary>
    /// Delete a session
    /// </summary>
    [HttpDelete("session/{sessionId}")]
    public async Task<ActionResult> DeleteSession(Guid sessionId)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized();
            }

            var session = await _context.AiChatSessions
                .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId);

            if (session == null)
            {
                return NotFound(new { message = "Không tìm thấy phiên chat" });
            }

            session.IsActive = false;
            await _context.SaveChangesAsync();

            return Ok(new { success = true, message = "Xóa phiên chat thành công" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting AI chat session");
            return StatusCode(500, new { message = "Lỗi khi xóa phiên chat" });
        }
    }

    private async Task<List<ListingCardDto>> ExtractListingsFromResponse(string response)
    {
        try
        {
            // Simple extraction: look for listing IDs in response
            // This is a basic implementation - can be improved
            var listings = new List<ListingCardDto>();
            
            // In practice, you might parse JSON from function response
            // For now, return empty list
            return listings;
        }
        catch
        {
            return new List<ListingCardDto>();
        }
    }
}
