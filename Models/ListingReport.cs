using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("listing_reports")]
public class ListingReport
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("listing_id")]
    public Guid ListingId { get; set; }

    [Column("reporter_id")]
    public Guid ReporterId { get; set; }

    [Column("reported_user_id")]
    public Guid? ReportedUserId { get; set; }

    [Required]
    [Column("reason_type")]
    [StringLength(50)]
    public string ReasonType { get; set; } = string.Empty;

    [Column("reason_text")]
    public string? ReasonText { get; set; }

    [Column("reporter_phone")]
    [StringLength(50)]
    public string ReporterPhone { get; set; } = string.Empty;

    [Column("reporter_email")]
    [StringLength(200)]
    public string ReporterEmail { get; set; } = string.Empty;


    [Column("status")]
    [StringLength(20)]
    public string Status { get; set; } = "pending";

    [Column("admin_notes")]
    public string? AdminNotes { get; set; }

    [Column("listing_snapshot")]
    public string? ListingSnapshot { get; set; }

    // Escalation fields
    [Column("is_escalated")]
    public bool IsEscalated { get; set; } = false;

    [Column("escalated_by")]
    public Guid? EscalatedBy { get; set; }

    [Column("escalated_at")]
    public DateTime? EscalatedAt { get; set; }

    [Column("escalation_reason")]
    [StringLength(500)]
    public string? EscalationReason { get; set; }

    [Column("escalation_severity")]
    [StringLength(20)]
    public string? EscalationSeverity { get; set; } // "critical", "high", "medium"

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime? UpdatedAt { get; set; }

    [Column("resolved_by")]
    public Guid? ResolvedBy { get; set; }

    [Column("resolved_at")]
    public DateTime? ResolvedAt { get; set; }

    // Navigation properties
    [ForeignKey("ReporterId")]
    public virtual User? Reporter { get; set; }

    [ForeignKey("ReportedUserId")]
    public virtual User? ReportedUser { get; set; }

    [ForeignKey("ListingId")]
    public virtual Listing? Listing { get; set; }
}
