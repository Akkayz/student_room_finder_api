namespace student_room_finder_api.DTOs.Admin;

public class CategoryDto
{
  public int CategoryId { get; set; }
  public string Name { get; set; } = string.Empty;
  public string? Description { get; set; }
  public string? IconUrl { get; set; }
  public int DisplayOrder { get; set; }
  public bool IsActive { get; set; }
  public int ListingCount { get; set; }
}

public class CreateCategoryRequest
{
  public string Name { get; set; } = string.Empty;
  public string? Description { get; set; }
  public string? IconUrl { get; set; }
  public int DisplayOrder { get; set; }
}

public class UpdateCategoryRequest
{
  public int CategoryId { get; set; }
  public string Name { get; set; } = string.Empty;
  public string? Description { get; set; }
  public string? IconUrl { get; set; }
  public int DisplayOrder { get; set; }
  public bool IsActive { get; set; }
}

public class DeleteCategoryRequest
{
  public int CategoryId { get; set; }
}

