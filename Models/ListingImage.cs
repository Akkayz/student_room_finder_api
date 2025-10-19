using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace student_room_finder_api.Models
{
    [Table("listing_images")]
    public class ListingImage
    {
        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Column("listing_id")]
        public Guid? ListingId { get; set; }

        [Required]
        [Column("image_url")]
        public string ImageUrl { get; set; } = string.Empty;

        [Column("is_primary")]
        public bool IsPrimary { get; set; } = false;

        // Navigation properties
        [ForeignKey("ListingId")]
        public virtual Listing? Listing { get; set; }
    }
}
