using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("user_reports")]
public class UserReport
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("reporter_id")]
    public Guid ReporterId { get; set; }

    [Column("reported_user_id")]
    public Guid ReportedUserId { get; set; }

    [Column("conversation_id")]
    public Guid? ConversationId { get; set; }

    [Required]
    [Column("reason_type")]
    [StringLength(50)]
    public string ReasonType { get; set; } = string.Empty; // "harassment", "fraud", "inappropriate", "other"

    [Column("reason_text")]
    public string? ReasonText { get; set; } // Text khi chọn "other"

    [Column("images")]
    public string? Images { get; set; } // JSON array of image URLs

    [Column("status")]
    [StringLength(20)]
    public string Status { get; set; } = "pending"; // "pending", "reviewed", "resolved", "rejected"

    [Column("admin_notes")]
    public string? AdminNotes { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    [ForeignKey("ReporterId")]
    public virtual User? Reporter { get; set; }

    [ForeignKey("ReportedUserId")]
    public virtual User? ReportedUser { get; set; }

    [ForeignKey("ConversationId")]
    public virtual Conversation? Conversation { get; set; }
}

