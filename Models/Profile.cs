using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models;

[Table("profiles")]
public class Profile
{
    [Key]
    [Column("id")]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("user_id")]
    public Guid? UserId { get; set; }

    [Column("avatar_url")]
    [StringLength(500)]
    public string? AvatarUrl { get; set; }

    [Column("gender")]
    [StringLength(20)]
    public string Gender { get; set; } = "other";

    [Column("dob")]
    public DateTime? DateOfBirth { get; set; }

    [Column("address")]
    [StringLength(500)]
    public string? Address { get; set; }

    [Column("bio")]
    [StringLength(1000)]
    public string? Bio { get; set; }

    [Column("is_trusted")]
    public bool IsTrusted { get; set; } = false;

    [Column("phone_verified")]
    public bool PhoneVerified { get; set; } = false;

    // Navigation property
    [ForeignKey("UserId")]
    public virtual User? User { get; set; }
}
