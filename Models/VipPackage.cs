using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("vip_packages")]
public class VipPackage
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Required]
  [Column("name")]
  [StringLength(50)]
  public string Name { get; set; } = string.Empty;

  [Column("description")]
  [StringLength(500)]
  public string? Description { get; set; }

  [Required]
  [Column("price")]
  public decimal Price { get; set; }

  [Required]
  [Column("duration_days")]
  public int DurationDays { get; set; } = 30;

  [Column("max_listings")]
  public int? MaxListings { get; set; }

  [Required]
  [Column("priority_level")]
  public int PriorityLevel { get; set; }

  [Required]
  [Column("skip_review")]
  public bool SkipReview { get; set; } = false;

  [Required]
  [Column("badge")]
  [StringLength(20)]
  public string Badge { get; set; } = string.Empty;

  [Column("is_active")]
  public bool IsActive { get; set; } = true;

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  [Column("updated_at")]
  public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

  public virtual ICollection<UserSubscription> UserSubscriptions { get; set; } = new List<UserSubscription>();
}
