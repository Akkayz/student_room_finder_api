using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("users")]
public class User
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [Column("full_name")]
    [StringLength(255)]
    public string FullName { get; set; } = string.Empty;

    [Column("email")]
    [StringLength(255)]
    [EmailAddress]
    public string? Email { get; set; }

    [Column("phone")]
    [StringLength(20)]
    public string? Phone { get; set; }

    [Column("password_hash")]
    public string? PasswordHash { get; set; }

    [Column("is_locked")]
    public bool IsLocked { get; set; } = false;

    [Column("chat_ban_until")]
    public DateTime? ChatBanUntil { get; set; }

    [Column("post_ban_until")]
    public DateTime? PostBanUntil { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public virtual ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
    public virtual Profile? Profile { get; set; }
    public virtual ICollection<UserOAuth> UserOAuths { get; set; } = new List<UserOAuth>();
    public virtual Wallet? Wallet { get; set; }
    public virtual ICollection<UserSubscription> UserSubscriptions { get; set; } = new List<UserSubscription>();
}
