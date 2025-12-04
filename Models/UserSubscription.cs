using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("user_subscriptions")]
public class UserSubscription
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Required]
  [Column("user_id")]
  public Guid UserId { get; set; }

  [Required]
  [Column("package_id")]
  public Guid PackageId { get; set; }

  [Required]
  [Column("start_date")]
  public DateTime StartDate { get; set; }

  [Required]
  [Column("end_date")]
  public DateTime EndDate { get; set; }

  [Required]
  [Column("status")]
  [StringLength(20)]
  public string Status { get; set; } = "active"; // "active", "expired", "cancelled"

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  [ForeignKey("UserId")]
  public virtual User User { get; set; } = null!;

  [ForeignKey("PackageId")]
  public virtual VipPackage Package { get; set; } = null!;
}
