using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models
{
    [Table("listings")]
    public class Listing
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("user_id")]
        public Guid? UserId { get; set; }

        [Column("category_id")]
        public int? CategoryId { get; set; }

        [Required]
        [Column("title")]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [Column("description")]
        public string? Description { get; set; }

        [Required]
        [Column("city")]
        [StringLength(100)]
        public string City { get; set; } = string.Empty;

        [Required]
        [Column("ward")]
        [StringLength(100)]
        public string Ward { get; set; } = string.Empty;

        [Column("street")]
        [StringLength(200)]
        public string? Street { get; set; }

        [Column("street_number")]
        [StringLength(20)]
        public string? StreetNumber { get; set; }

        [Column("latitude", TypeName = "decimal(10,8)")]
        public decimal? Latitude { get; set; }

        [Column("longitude", TypeName = "decimal(11,8)")]
        public decimal? Longitude { get; set; }

        [Column("area", TypeName = "numeric(10,2)")]
        public decimal? Area { get; set; }

        [Column("rent_price", TypeName = "numeric(15,2)")]
        public decimal RentPrice { get; set; }

        [Column("deposit", TypeName = "numeric(15,2)")]
        public decimal? Deposit { get; set; }

        [Column("image_urls")]
        public string[]? ImageUrls { get; set; }

        [Column("status")]
        [StringLength(20)]
        public string Status { get; set; } = "draft"; // draft, pending, published, rejected, hidden, archived

        [Column("priority_level")]
        public int PriorityLevel { get; set; } = 0; // VIP priority: 0=normal, 1=bronze, 2=silver, 3=gold

        [Column("hidden_reason")]
        public string? HiddenReason { get; set; }

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Column("updated_at")]
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        [Column("expires_at")]
        public DateTime? ExpiresAt { get; set; }

        [Column("deleted_at")]
        public DateTime? DeletedAt { get; set; }

        // Navigation properties
        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        [ForeignKey("CategoryId")]
        public virtual Category? Category { get; set; }

        public virtual ICollection<ListingImage> ListingImages { get; set; } = new List<ListingImage>();
        public virtual ICollection<Review> Reviews { get; set; } = new List<Review>();
        public virtual ICollection<ListingReview> ListingReviews { get; set; } = new List<ListingReview>();
        public virtual ICollection<Conversation> Conversations { get; set; } = new List<Conversation>();
    }
}
