namespace student_room_finder_api.DTOs.Admin;

public class ListingListDto
{
  public Guid ListingId { get; set; }
  public string? Title { get; set; }
  public string? CategoryName { get; set; }
  public string? City { get; set; }
  public string? District { get; set; }
  public decimal RentPrice { get; set; }
  public decimal? Deposit { get; set; }
  public string Status { get; set; } = "draft";
  public DateTime CreatedAt { get; set; }
  public Guid UserId { get; set; }
  public string? UserFullName { get; set; }
  public string? UserEmail { get; set; }
  public string? ThumbnailUrl { get; set; }
}

public class ApproveListingRequest
{
  public Guid ListingId { get; set; }
  public bool IsApproved { get; set; }
  public string? Note { get; set; }
}

public class DeleteListingRequest
{
  public Guid ListingId { get; set; }
  public string? Reason { get; set; }
}

public class ListingFilterRequest
{
  public string? Status { get; set; }
  public int? CategoryId { get; set; }
  public Guid? UserId { get; set; }
  public string? City { get; set; }
  public DateTime? FromDate { get; set; }
  public DateTime? ToDate { get; set; }
  public int Page { get; set; } = 1;
  public int PageSize { get; set; } = 20;
}

