namespace student_room_finder_api.Authorization;

public static class PolicyNames
{
  // Role-based policies
  public const string RequireAdminRole = "RequireAdminRole";
  public const string RequireStaffRole = "RequireStaffRole";
  public const string RequireStaffOrAdminRole = "RequireStaffOrAdminRole";
  public const string RequireUserRole = "RequireUserRole";
  
  // Feature-based policies
  public const string CanManageUsers = "CanManageUsers";
  public const string CanManageRoles = "CanManageRoles";
  public const string CanManageCategories = "CanManageCategories";
  public const string CanApproveListings = "CanApproveListings";
  public const string CanViewAllListings = "CanViewAllListings";
  public const string CanManageAllListings = "CanManageAllListings"; // Admin can restore deleted listings
  public const string CanDeleteAnyListing = "CanDeleteAnyListing";
  public const string CanViewStatistics = "CanViewStatistics";
}

