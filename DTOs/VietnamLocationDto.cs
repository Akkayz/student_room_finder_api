namespace student_room_finder_api.DTOs
{
    public class VietnamLocationDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // "province", "district", "ward"
        public string? ParentCode { get; set; }
    }
}
