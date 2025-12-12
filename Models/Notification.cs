using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("notifications")]
public class Notification
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Column("user_id")]
  public Guid UserId { get; set; }

  [Required]
  [Column("type")]
  [StringLength(50)]
  public string Type { get; set; } = string.Empty; 
  // Allowed types: chat_ban, comment, listing_approved, listing_hidden, listing_rejected,
  // listing_violated, new_listing, new_message, system, violation_warning, report_escalated

  [Required]
  [Column("title")]
  public string Title { get; set; } = string.Empty;

  [Required]
  [Column("message")]
  public string Message { get; set; } = string.Empty;

  [Column("related_type")]
  [StringLength(50)]
  public string? RelatedType { get; set; } // listing, conversation, review

  [Column("related_id")]
  public Guid? RelatedId { get; set; }

  [Column("action_url")]
  public string? ActionUrl { get; set; }

  [Column("is_read")]
  public bool IsRead { get; set; } = false;

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  // Navigation properties
  [ForeignKey("UserId")]
  public virtual User? User { get; set; }
}

