using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("transactions")]
public class Transaction
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Required]
  [Column("wallet_id")]
  public Guid WalletId { get; set; }

  [Required]
  [Column("type")]
  [StringLength(20)]
  public string Type { get; set; } = string.Empty; // "deposit", "purchase", "refund"

  [Required]
  [Column("amount")]
  public decimal Amount { get; set; }

  [Column("description")]
  [StringLength(255)]
  public string? Description { get; set; }

  [Column("payment_order_code")]
  public long? PaymentOrderCode { get; set; }

  [Required]
  [Column("status")]
  [StringLength(20)]
  public string Status { get; set; } = "pending"; // "pending", "completed", "failed", "cancelled"

  [Column("transaction_code")]
  [StringLength(100)]
  public string? TransactionCode { get; set; }

  [Column("paid_at")]
  public DateTime? PaidAt { get; set; }

  [Column("bank_name")]
  [StringLength(100)]
  public string? BankName { get; set; }

  [Column("account_number")]
  [StringLength(50)]
  public string? AccountNumber { get; set; }

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  [Column("updated_at")]
  public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

  [ForeignKey("WalletId")]
  public virtual Wallet Wallet { get; set; } = null!;
}
