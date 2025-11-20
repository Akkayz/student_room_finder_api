using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("listing_reviews")]
public class ListingReview
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Column("listing_id")]
  public Guid ListingId { get; set; }

  [Column("reviewer_id")]
  public Guid? ReviewerId { get; set; }

  [Required]
  [Column("action")]
  [StringLength(20)]
  public string Action { get; set; } = string.Empty; // approved, rejected, hidden, unhidden

  [Column("reason")]
  public string? Reason { get; set; }

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  // Navigation properties
  [ForeignKey("ListingId")]
  public virtual Listing? Listing { get; set; }

  [ForeignKey("ReviewerId")]
  public virtual User? Reviewer { get; set; }
}

