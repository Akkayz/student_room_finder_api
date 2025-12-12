namespace student_room_finder_api.Models;

/// <summary>
/// Constants for audit log actions.
/// IMPORTANT: These values are IMMUTABLE - never rename existing actions, only add new ones.
/// </summary>
public static class AuditActions
{
  // ==================== USER MANAGEMENT ====================
  /// <summary>User account was locked by admin</summary>
  public const string UserLocked = "UserLocked";
  
  /// <summary>User account was unlocked by admin</summary>
  public const string UserUnlocked = "UserUnlocked";
  
  /// <summary>User account was deleted</summary>
  public const string UserDeleted = "UserDeleted";
  
  /// <summary>User's role was changed (added/removed)</summary>
  public const string UserRoleChanged = "UserRoleChanged";
  
  /// <summary>User's profile was updated</summary>
  public const string ProfileUpdated = "ProfileUpdated";
  
  /// <summary>User was banned from chat</summary>
  public const string UserChatBanned = "UserChatBanned";
  
  /// <summary>User was banned from posting</summary>
  public const string UserPostBanned = "UserPostBanned";
  
  /// <summary>User ban was removed</summary>
  public const string UserUnbanned = "UserUnbanned";

  // ==================== LISTING MANAGEMENT ====================
  /// <summary>Listing was approved by staff/admin</summary>
  public const string ListingApproved = "ListingApproved";
  
  /// <summary>Listing was rejected by staff/admin</summary>
  public const string ListingRejected = "ListingRejected";
  
  /// <summary>Listing was hidden by staff/admin</summary>
  public const string ListingHidden = "ListingHidden";
  
  /// <summary>Listing was unhidden by staff/admin</summary>
  public const string ListingUnhidden = "ListingUnhidden";
  
  /// <summary>Listing was deleted (soft delete)</summary>
  public const string ListingDeleted = "ListingDeleted";
  
  /// <summary>Listing was restored from deleted state</summary>
  public const string ListingRestored = "ListingRestored";
  
  /// <summary>Listing was updated</summary>
  public const string ListingUpdated = "ListingUpdated";

  // ==================== REPORT MANAGEMENT ====================
  /// <summary>User report was resolved</summary>
  public const string UserReportResolved = "UserReportResolved";
  
  /// <summary>Listing report was resolved</summary>
  public const string ListingReportResolved = "ListingReportResolved";

  // ==================== SUBSCRIPTION & FINANCIAL ====================
  /// <summary>Subscription was granted by admin</summary>
  public const string VipGranted = "VipGranted";
  
  /// <summary>Subscription was revoked by admin</summary>
  public const string VipRevoked = "VipRevoked";
  
  /// <summary>Subscription was extended by admin</summary>
  public const string VipExtended = "VipExtended";
  
  /// <summary>Subscription package was purchased by user</summary>
  public const string VipPurchased = "VipPurchased";
  
  /// <summary>Wallet balance was adjusted by admin (credit/debit)</summary>
  public const string WalletAdjustedByAdmin = "WalletAdjustedByAdmin";
  
  /// <summary>Wallet deduction failed (important for fraud detection)</summary>
  public const string WalletDeductFailed = "WalletDeductFailed";

  // ==================== CATEGORY MANAGEMENT ====================
  /// <summary>Category was created</summary>
  public const string CategoryCreated = "CategoryCreated";
  
  /// <summary>Category was updated</summary>
  public const string CategoryUpdated = "CategoryUpdated";
  
  /// <summary>Category was deleted</summary>
  public const string CategoryDeleted = "CategoryDeleted";

  // ==================== ENTITY TYPES ====================
  public static class EntityTypes
  {
    public const string User = "User";
    public const string Listing = "Listing";
    public const string Wallet = "Wallet";
    public const string UserSubscription = "UserSubscription";
    public const string UserReport = "UserReport";
    public const string ListingReport = "ListingReport";
    public const string Category = "Category";
    public const string Profile = "Profile";
  }

  /// <summary>
  /// Get human-readable display name for action
  /// </summary>
  public static string GetDisplayName(string action) => action switch
  {
    UserLocked => "Khóa tài khoản",
    UserUnlocked => "Mở khóa tài khoản",
    UserDeleted => "Xóa tài khoản",
    UserRoleChanged => "Thay đổi vai trò",
    ProfileUpdated => "Cập nhật hồ sơ",
    UserChatBanned => "Cấm chat",
    UserPostBanned => "Cấm đăng tin",
    UserUnbanned => "Gỡ cấm",
    ListingApproved => "Duyệt bài đăng",
    ListingRejected => "Từ chối bài đăng",
    ListingDeleted => "Xóa bài đăng",
    ListingRestored => "Khôi phục bài đăng",
    ListingUpdated => "Cập nhật bài đăng",
    UserReportResolved => "Xử lý báo cáo người dùng",
    ListingReportResolved => "Xử lý báo cáo bài đăng",
    VipGranted => "Kích hoạt gói",
    VipRevoked => "Hủy gói",
    VipExtended => "Gia hạn gói",
    VipPurchased => "Mua gói đăng ký",
    WalletAdjustedByAdmin => "Điều chỉnh ví (Admin)",
    WalletDeductFailed => "Trừ ví thất bại",
    CategoryCreated => "Tạo danh mục",
    CategoryUpdated => "Cập nhật danh mục",
    CategoryDeleted => "Xóa danh mục",
    _ => action
  };

  /// <summary>
  /// Get all available actions for filter dropdown
  /// </summary>
  public static IEnumerable<(string Value, string DisplayName)> GetAllActions()
  {
    yield return (UserLocked, GetDisplayName(UserLocked));
    yield return (UserUnlocked, GetDisplayName(UserUnlocked));
    yield return (UserDeleted, GetDisplayName(UserDeleted));
    yield return (UserRoleChanged, GetDisplayName(UserRoleChanged));
    yield return (ProfileUpdated, GetDisplayName(ProfileUpdated));
    yield return (UserChatBanned, GetDisplayName(UserChatBanned));
    yield return (UserPostBanned, GetDisplayName(UserPostBanned));
    yield return (UserUnbanned, GetDisplayName(UserUnbanned));
    yield return (ListingApproved, GetDisplayName(ListingApproved));
    yield return (ListingRejected, GetDisplayName(ListingRejected));
    yield return (ListingDeleted, GetDisplayName(ListingDeleted));
    yield return (ListingRestored, GetDisplayName(ListingRestored));
    yield return (ListingUpdated, GetDisplayName(ListingUpdated));
    yield return (UserReportResolved, GetDisplayName(UserReportResolved));
    yield return (ListingReportResolved, GetDisplayName(ListingReportResolved));
    yield return (VipGranted, GetDisplayName(VipGranted));
    yield return (VipRevoked, GetDisplayName(VipRevoked));
    yield return (VipExtended, GetDisplayName(VipExtended));
    yield return (VipPurchased, GetDisplayName(VipPurchased));
    yield return (WalletAdjustedByAdmin, GetDisplayName(WalletAdjustedByAdmin));
    yield return (WalletDeductFailed, GetDisplayName(WalletDeductFailed));
    yield return (CategoryCreated, GetDisplayName(CategoryCreated));
    yield return (CategoryUpdated, GetDisplayName(CategoryUpdated));
    yield return (CategoryDeleted, GetDisplayName(CategoryDeleted));
  }
}
