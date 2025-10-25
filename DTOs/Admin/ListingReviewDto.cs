namespace student_room_finder_api.DTOs.Admin;

public class ListingReviewDto
{
  public Guid Id { get; set; }
  public Guid ListingId { get; set; }
  public string ListingTitle { get; set; } = string.Empty;
  public Guid? ReviewerId { get; set; }
  public string? ReviewerName { get; set; }
  public string Action { get; set; } = string.Empty; // approved, rejected, hidden
  public string? Reason { get; set; }
  public DateTime CreatedAt { get; set; }
}

public class ApproveListingRequest
{
  public Guid ListingId { get; set; }
}

public class RejectListingRequest
{
  public Guid ListingId { get; set; }
  public string Reason { get; set; } = string.Empty; // Bắt buộc
}

public class HideListingRequest
{
  public Guid ListingId { get; set; }
  public string Reason { get; set; } = string.Empty; // Bắt buộc
}

public class RestoreListingRequest
{
  public Guid ListingId { get; set; }
}

public class UnhideListingRequest
{
  public Guid ListingId { get; set; }
}

public class ListingReviewResponse
{
  public bool Success { get; set; }
  public string Message { get; set; } = string.Empty;
  public string NewStatus { get; set; } = string.Empty;
}

public class GetListingReviewHistoryResponse
{
  public List<ListingReviewDto> Reviews { get; set; } = new();
  public int TotalCount { get; set; }
}

