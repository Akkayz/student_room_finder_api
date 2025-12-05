using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

/// <summary>
/// Audit log table for tracking all important system actions.
/// This table should be IMMUTABLE - records should never be deleted or modified.
/// </summary>
[Table("audit_logs")]
public class AuditLog
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  /// <summary>
  /// The user who performed the action (admin/staff/user)
  /// </summary>
  [Required]
  [Column("user_id")]
  public Guid UserId { get; set; }

  /// <summary>
  /// Username/FullName at the time of action (for historical reference)
  /// </summary>
  [Required]
  [Column("user_name")]
  [StringLength(200)]
  public string UserName { get; set; } = string.Empty;

  /// <summary>
  /// The action performed (e.g., "UserLocked", "ListingApproved", "VipGranted")
  /// </summary>
  [Required]
  [Column("action")]
  [StringLength(50)]
  public string Action { get; set; } = string.Empty;

  /// <summary>
  /// Type of entity being acted upon (e.g., "User", "Listing", "Wallet")
  /// </summary>
  [Required]
  [Column("entity_type")]
  [StringLength(50)]
  public string EntityType { get; set; } = string.Empty;

  /// <summary>
  /// ID of the entity being acted upon (nullable for system-level actions)
  /// </summary>
  [Column("entity_id")]
  public Guid? EntityId { get; set; }

  /// <summary>
  /// JSON representation of values before the change (nullable for create actions)
  /// </summary>
  [Column("old_values", TypeName = "jsonb")]
  public string? OldValues { get; set; }

  /// <summary>
  /// JSON representation of values after the change (nullable for delete actions)
  /// </summary>
  [Column("new_values", TypeName = "jsonb")]
  public string? NewValues { get; set; }

  /// <summary>
  /// IP address of the user performing the action
  /// </summary>
  [Column("ip_address")]
  [StringLength(45)] // IPv6 max length
  public string? IpAddress { get; set; }

  /// <summary>
  /// User agent/browser information
  /// </summary>
  [Column("user_agent")]
  [StringLength(500)]
  public string? UserAgent { get; set; }

  /// <summary>
  /// Timestamp of the action (always stored in UTC)
  /// </summary>
  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  // Navigation property (optional - for querying user details)
  [ForeignKey("UserId")]
  public virtual User? User { get; set; }
}
