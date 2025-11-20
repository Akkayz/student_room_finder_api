using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("user_violations")]
public class UserViolation
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [Column("user_id")]
    public Guid UserId { get; set; }

    [Required]
    [Column("violation_type")]
    [StringLength(50)]
    public string ViolationType { get; set; } = string.Empty; // "listing" or "chat"

    [Column("report_id")]
    public Guid? ReportId { get; set; } // Reference to listing_reports or user_reports

    [Required]
    [Column("action_taken")]
    [StringLength(50)]
    public string ActionTaken { get; set; } = string.Empty; // "warning", "hide_listing", "ban_chat_12h", etc.

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    [ForeignKey("UserId")]
    public virtual User? User { get; set; }
}
