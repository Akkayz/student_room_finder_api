using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models
{
    [Table("reviews")]
    public class Review
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("listing_id")]
        public Guid? ListingId { get; set; }

        [Column("reviewer_id")]
        public Guid? ReviewerId { get; set; }

        [Column("rating")]
        public int Rating { get; set; } // 1-5 stars

        [Column("comment")]
        public string? Comment { get; set; }

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        [ForeignKey("ListingId")]
        public virtual Listing? Listing { get; set; }

        [ForeignKey("ReviewerId")]
        public virtual User? Reviewer { get; set; }
    }
}
