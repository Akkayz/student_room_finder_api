namespace student_room_finder_api.DTOs
{
    public class CreateListingResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public ListingDto? Listing { get; set; }
    }

    public class ListingDto
    {
        public Guid Id { get; set; }
        public int? CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string City { get; set; } = string.Empty;
        public string Ward { get; set; } = string.Empty;
        public string? Street { get; set; }
        public string? StreetNumber { get; set; }
        public decimal? Area { get; set; }
        public decimal RentPrice { get; set; }
        public decimal? Deposit { get; set; }
        public string[]? ImageUrls { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? HiddenReason { get; set; } // Reason for hiding (when status = hidden)
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public DateTime? ExpiresAt { get; set; } // Ngày hết hạn bài đăng
        public UserDto? User { get; set; }
        public string? RejectionReason { get; set; } // Latest rejection reason
        public DateTime? RejectionDate { get; set; } // Latest rejection date
    }

    public class UserDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string? Picture { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<string> Roles { get; set; } = new();
    }
}
