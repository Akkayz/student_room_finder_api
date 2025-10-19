namespace student_room_finder_api.DTOs
{
    public class UpdateAvatarResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string? AvatarUrl { get; set; }
    }
}

