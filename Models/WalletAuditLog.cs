using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("wallet_audit_logs")]
public class WalletAuditLog
{
  [Key]
  [Column("id")]
  public Guid Id { get; set; } = Guid.NewGuid();

  [Required]
  [Column("wallet_id")]
  public Guid WalletId { get; set; }

  [Required]
  [Column("admin_id")]
  public Guid AdminId { get; set; }

  [Required]
  [Column("action")]
  [StringLength(50)]
  public string Action { get; set; } = string.Empty;

  [Column("amount")]
  public decimal Amount { get; set; }

  [Column("balance_before")]
  public decimal BalanceBefore { get; set; }

  [Column("balance_after")]
  public decimal BalanceAfter { get; set; }

  [Required]
  [Column("reason")]
  [StringLength(500)]
  public string Reason { get; set; } = string.Empty;

  [Column("related_id")]
  public Guid? RelatedId { get; set; }

  [Column("created_at")]
  public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

  [ForeignKey("WalletId")]
  public virtual Wallet Wallet { get; set; } = null!;

  [ForeignKey("AdminId")]
  public virtual User Admin { get; set; } = null!;
}
