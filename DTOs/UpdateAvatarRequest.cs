using System.ComponentModel.DataAnnotations;

namespace student_room_finder_api.DTOs
{
    public class UpdateAvatarRequest
    {
        [Required(ErrorMessage = "URL avatar là bắt buộc")]
        [Url(ErrorMessage = "URL avatar không hợp lệ")]
        public string AvatarUrl { get; set; } = string.Empty;
    }
}

