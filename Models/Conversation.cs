using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("conversations")]
public class Conversation
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Column("listing_id")]
  public Guid ListingId { get; set; }

  [Column("landlord_id")]
  public Guid LandlordId { get; set; }

  [Column("tenant_id")]
  public Guid TenantId { get; set; }

  [Column("last_message_at")]
  public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  // Navigation properties
  [ForeignKey("ListingId")]
  public virtual Listing? Listing { get; set; }

  [ForeignKey("LandlordId")]
  public virtual User? Landlord { get; set; }

  [ForeignKey("TenantId")]
  public virtual User? Tenant { get; set; }

  public virtual ICollection<Message> Messages { get; set; } = new List<Message>();
}

