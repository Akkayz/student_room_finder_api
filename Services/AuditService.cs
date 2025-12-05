using System.Security.Claims;
using System.Text.Json;
using student_room_finder_api.Data;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

/// <summary>
/// Service for logging audit entries.
/// Automatically captures IP address and User-Agent from HttpContext.
/// </summary>
public class AuditService : IAuditService
{
  private readonly ApplicationDbContext _context;
  private readonly IHttpContextAccessor _httpContextAccessor;
  private readonly ILogger<AuditService> _logger;

  private static readonly JsonSerializerOptions JsonOptions = new()
  {
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    WriteIndented = false
  };

  public AuditService(
    ApplicationDbContext context,
    IHttpContextAccessor httpContextAccessor,
    ILogger<AuditService> logger)
  {
    _context = context;
    _httpContextAccessor = httpContextAccessor;
    _logger = logger;
  }

  public async Task LogAsync(
    Guid userId,
    string userName,
    string action,
    string entityType,
    Guid? entityId = null,
    object? oldValues = null,
    object? newValues = null)
  {
    try
    {
      var httpContext = _httpContextAccessor.HttpContext;
      
      var auditLog = new AuditLog
      {
        UserId = userId,
        UserName = userName,
        Action = action,
        EntityType = entityType,
        EntityId = entityId,
        OldValues = oldValues != null ? JsonSerializer.Serialize(oldValues, JsonOptions) : null,
        NewValues = newValues != null ? JsonSerializer.Serialize(newValues, JsonOptions) : null,
        IpAddress = GetClientIpAddress(httpContext),
        UserAgent = GetUserAgent(httpContext),
        CreatedAt = DateTime.UtcNow
      };

      _context.AuditLogs.Add(auditLog);
      await _context.SaveChangesAsync();

      _logger.LogInformation(
        "Audit: {Action} on {EntityType} ({EntityId}) by {UserName} ({UserId}) from {IpAddress}",
        action, entityType, entityId, userName, userId, auditLog.IpAddress);
    }
    catch (Exception ex)
    {
      // Don't throw - audit logging should never break the main operation
      _logger.LogError(ex, 
        "Failed to log audit entry: {Action} on {EntityType} ({EntityId}) by {UserId}",
        action, entityType, entityId, userId);
    }
  }

  public async Task LogAsync(
    string action,
    string entityType,
    Guid? entityId = null,
    object? oldValues = null,
    object? newValues = null)
  {
    var httpContext = _httpContextAccessor.HttpContext;
    
    if (httpContext?.User == null)
    {
      _logger.LogWarning("Cannot log audit entry: No authenticated user in HttpContext");
      return;
    }

    var userIdClaim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    var userNameClaim = httpContext.User.FindFirst(ClaimTypes.Name)?.Value 
                       ?? httpContext.User.FindFirst("name")?.Value
                       ?? "Unknown";

    if (!Guid.TryParse(userIdClaim, out var userId))
    {
      _logger.LogWarning("Cannot log audit entry: Invalid user ID in claims");
      return;
    }

    await LogAsync(userId, userNameClaim, action, entityType, entityId, oldValues, newValues);
  }

  private static string? GetClientIpAddress(HttpContext? httpContext)
  {
    if (httpContext == null) return null;

    // Check for forwarded IP (when behind a proxy/load balancer)
    var forwardedFor = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
    if (!string.IsNullOrEmpty(forwardedFor))
    {
      // Take the first IP if there are multiple
      return forwardedFor.Split(',')[0].Trim();
    }

    // Check for real IP header (some proxies use this)
    var realIp = httpContext.Request.Headers["X-Real-IP"].FirstOrDefault();
    if (!string.IsNullOrEmpty(realIp))
    {
      return realIp;
    }

    // Fall back to connection remote IP
    return httpContext.Connection.RemoteIpAddress?.ToString();
  }

  private static string? GetUserAgent(HttpContext? httpContext)
  {
    if (httpContext == null) return null;

    var userAgent = httpContext.Request.Headers["User-Agent"].FirstOrDefault();
    
    // Truncate if too long (max 500 chars as per model)
    if (userAgent?.Length > 500)
    {
      userAgent = userAgent[..500];
    }

    return userAgent;
  }
}
