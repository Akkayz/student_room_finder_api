namespace student_room_finder_api.Services;

/// <summary>
/// Service interface for logging audit entries.
/// Audit logs are immutable and should never be deleted.
/// </summary>
public interface IAuditService
{
  /// <summary>
  /// Log an audit entry for a user action.
  /// </summary>
  /// <param name="userId">ID of the user performing the action</param>
  /// <param name="userName">Name of the user (for historical reference)</param>
  /// <param name="action">Action being performed (use AuditActions constants)</param>
  /// <param name="entityType">Type of entity being acted upon (use AuditActions.EntityTypes constants)</param>
  /// <param name="entityId">ID of the entity (nullable for system-level actions)</param>
  /// <param name="oldValues">Object representing values before the change (will be serialized to JSON)</param>
  /// <param name="newValues">Object representing values after the change (will be serialized to JSON)</param>
  /// <returns>Task representing the async operation</returns>
  Task LogAsync(
    Guid userId,
    string userName,
    string action,
    string entityType,
    Guid? entityId = null,
    object? oldValues = null,
    object? newValues = null);

  /// <summary>
  /// Log an audit entry using the current authenticated user from HttpContext.
  /// </summary>
  /// <param name="action">Action being performed (use AuditActions constants)</param>
  /// <param name="entityType">Type of entity being acted upon</param>
  /// <param name="entityId">ID of the entity (nullable for system-level actions)</param>
  /// <param name="oldValues">Object representing values before the change</param>
  /// <param name="newValues">Object representing values after the change</param>
  /// <returns>Task representing the async operation</returns>
  Task LogAsync(
    string action,
    string entityType,
    Guid? entityId = null,
    object? oldValues = null,
    object? newValues = null);
}
