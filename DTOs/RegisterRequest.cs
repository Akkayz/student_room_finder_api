using System.ComponentModel.DataAnnotations;

namespace student_room_finder_api.DTOs;

public class RegisterRequest
{
    [Required(ErrorMessage = "Tên đăng nhập là bắt buộc")]
    [MinLength(6, ErrorMessage = "Tên đăng nhập phải có ít nhất 6 ký tự")]
    [MaxLength(20, ErrorMessage = "Tên đăng nhập không được vượt quá 20 ký tự")]
    [RegularExpression(@"^[a-zA-Z0-9_]+$", ErrorMessage = "Tên đăng nhập chỉ được chứa chữ cái, số và dấu gạch dưới")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mật khẩu là bắt buộc")]
    [MinLength(8, ErrorMessage = "Mật khẩu phải có ít nhất 8 ký tự")]
    [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&])[A-Za-z\d@$!%*?&]+$", 
        ErrorMessage = "Mật khẩu phải chứa ít nhất 1 chữ hoa, 1 chữ thường, 1 số và 1 ký tự đặc biệt")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Xác nhận mật khẩu là bắt buộc")]
    [Compare("Password", ErrorMessage = "Mật khẩu xác nhận không khớp")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public string? FullName { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }
}
