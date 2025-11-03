using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("messages")]
public class Message
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Column("conversation_id")]
  public Guid ConversationId { get; set; }

  [Column("sender_id")]
  public Guid SenderId { get; set; }

  [Required]
  [Column("content")]
  public string Content { get; set; } = string.Empty;

  [Column("listing_id")]
  public Guid? ListingId { get; set; } // Optional: reference to listing being discussed in this message

  [Column("is_read")]
  public bool IsRead { get; set; } = false;

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  // Navigation properties
  [ForeignKey("ConversationId")]
  public virtual Conversation? Conversation { get; set; }

  [ForeignKey("SenderId")]
  public virtual User? Sender { get; set; }

  [ForeignKey("ListingId")]
  public virtual Listing? Listing { get; set; }
}

