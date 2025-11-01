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
  public DateTime? LastMessageAt { get; set; }

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  // Privacy and moderation fields
  [Column("is_hidden_by_landlord")]
  public bool IsHiddenByLandlord { get; set; } = false;

  [Column("is_hidden_by_tenant")]
  public bool IsHiddenByTenant { get; set; } = false;

  [Column("is_spam_by_landlord")]
  public bool IsSpamByLandlord { get; set; } = false;

  [Column("is_spam_by_tenant")]
  public bool IsSpamByTenant { get; set; } = false;

  [Column("is_blocked_by_landlord")]
  public bool IsBlockedByLandlord { get; set; } = false;

  [Column("is_blocked_by_tenant")]
  public bool IsBlockedByTenant { get; set; } = false;

  // Navigation properties
  [ForeignKey("ListingId")]
  public virtual Listing? Listing { get; set; }

  [ForeignKey("LandlordId")]
  public virtual User? Landlord { get; set; }

  [ForeignKey("TenantId")]
  public virtual User? Tenant { get; set; }

  public virtual ICollection<Message> Messages { get; set; } = new List<Message>();
}

