using System.ComponentModel.DataAnnotations;

namespace student_room_finder_api.DTOs
{
    public class CreateListingRequest
    {
        [Required(ErrorMessage = "Loại tin là bắt buộc")]
        public int CategoryId { get; set; }

        [Required(ErrorMessage = "Tiêu đề là bắt buộc")]
        [StringLength(200, ErrorMessage = "Tiêu đề không được vượt quá 200 ký tự")]
        public string Title { get; set; } = string.Empty;

        [StringLength(2000, ErrorMessage = "Mô tả không được vượt quá 2000 ký tự")]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Tỉnh/thành phố là bắt buộc")]
        [StringLength(100, ErrorMessage = "Tỉnh/thành phố không được vượt quá 100 ký tự")]
        public string City { get; set; } = string.Empty;

        [Required(ErrorMessage = "Quận/huyện là bắt buộc")]
        [StringLength(100, ErrorMessage = "Quận/huyện không được vượt quá 100 ký tự")]
        public string District { get; set; } = string.Empty;

        [Required(ErrorMessage = "Phường/xã là bắt buộc")]
        [StringLength(100, ErrorMessage = "Phường/xã không được vượt quá 100 ký tự")]
        public string Ward { get; set; } = string.Empty;

        [StringLength(200, ErrorMessage = "Đường phố không được vượt quá 200 ký tự")]
        public string? Street { get; set; }

        [StringLength(20, ErrorMessage = "Số nhà không được vượt quá 20 ký tự")]
        public string? StreetNumber { get; set; }

        [Range(1, 10000, ErrorMessage = "Diện tích phải từ 1 đến 10000 m²")]
        public decimal? Area { get; set; }

        [Range(0, 999999999999, ErrorMessage = "Giá thuê phải từ 0 đến 999,999,999,999 VNĐ")]
        public decimal RentPrice { get; set; }

        [Range(0, 999999999999, ErrorMessage = "Tiền cọc phải từ 0 đến 999,999,999,999 VNĐ")]
        public decimal? Deposit { get; set; }

        public string[]? ImageUrls { get; set; }

        [StringLength(20, ErrorMessage = "Trạng thái không được vượt quá 20 ký tự")]
        public string Status { get; set; } = "draft";
    }
}
