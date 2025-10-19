using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models
{
    [Table("rental_requests")]
    public class RentalRequest
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("listing_id")]
        public Guid? ListingId { get; set; }

        [Column("tenant_id")]
        public Guid? TenantId { get; set; }

        [Column("message")]
        public string? Message { get; set; }

        [Column("status")]
        [StringLength(20)]
        public string Status { get; set; } = "pending"; // pending, accepted, rejected

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        [ForeignKey("ListingId")]
        public virtual Listing? Listing { get; set; }

        [ForeignKey("TenantId")]
        public virtual User? Tenant { get; set; }
    }
}
