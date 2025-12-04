using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("wallets")]
public class Wallet
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Required]
  [Column("user_id")]
  public Guid UserId { get; set; }

  [Required]
  [Column("balance")]
  public decimal Balance { get; set; } = 0;

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  [Column("updated_at")]
  public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

  [ForeignKey("UserId")]
  public virtual User User { get; set; } = null!;

  public virtual ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
}
