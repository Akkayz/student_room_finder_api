namespace student_room_finder_api.DTOs;

public class FavoriteDto
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ListingId { get; set; }
    public DateTime CreatedAt { get; set; }
    
    // Listing details (for favorites list page)
    public string? ListingTitle { get; set; }
    public string? ListingCity { get; set; }
    public string? ListingDistrict { get; set; }
    public string? ListingWard { get; set; }
    public decimal? ListingRentPrice { get; set; }
    public string[]? ListingImageUrls { get; set; }
    public string? ListingStatus { get; set; }
}

public class AddFavoriteRequest
{
    public Guid ListingId { get; set; }
}

public class RemoveFavoriteRequest
{
    public Guid ListingId { get; set; }
}

public class FavoriteResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public bool IsFavorited { get; set; } // For toggle functionality
}

public class GetFavoritesResponse
{
    public List<FavoriteDto> Favorites { get; set; } = new List<FavoriteDto>();
    public int TotalCount { get; set; }
}

public class CheckFavoriteResponse
{
    public bool IsFavorited { get; set; }
}

