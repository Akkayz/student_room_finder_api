using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

/// <summary>
/// Lịch sử xem tin đăng của người dùng
/// </summary>
[Table("view_history")]
public class ViewHistory
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Required]
  [Column("user_id")]
  public Guid UserId { get; set; }

  [Required]
  [Column("listing_id")]
  public Guid ListingId { get; set; }

  [Column("viewed_at")]
  public DateTime ViewedAt { get; set; } = DateTime.UtcNow;

  // Navigation properties
  [ForeignKey("UserId")]
  public virtual User User { get; set; } = null!;

  [ForeignKey("ListingId")]
  public virtual Listing Listing { get; set; } = null!;
}
