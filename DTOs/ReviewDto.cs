namespace student_room_finder_api.DTOs;

/// <summary>
/// Request cập nhật đánh giá
/// </summary>
public class UpdateReviewRequest
{
  /// <summary>
  /// Điểm đánh giá (1-5 sao)
  /// </summary>
  public int? Rating { get; set; }

  /// <summary>
  /// Nội dung đánh giá
  /// </summary>
  public string? Comment { get; set; }
}

/// <summary>
/// Response đánh giá
/// </summary>
public class ReviewDto
{
  public Guid Id { get; set; }
  public Guid? ListingId { get; set; }
  public Guid? ReviewerId { get; set; }
  public string? ReviewerName { get; set; }
  public string? ReviewerAvatar { get; set; }
  public int Rating { get; set; }
  public string? Comment { get; set; }
  public DateTime CreatedAt { get; set; }
}
