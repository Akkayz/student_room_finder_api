using System.ComponentModel.DataAnnotations;

namespace student_room_finder_api.DTOs
{
    public class UpdateListingImagesRequest
    {
        [Required(ErrorMessage = "Danh sách URL hình ảnh là bắt buộc")]
        public string[] ImageUrls { get; set; } = Array.Empty<string>();
    }
}

