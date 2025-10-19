using student_room_finder_api.DTOs;

namespace student_room_finder_api.Services;

public interface IAuthService
{
    Task<RegisterResponse> RegisterAsync(RegisterRequest request);
    Task<LoginResponse> LoginAsync(LoginRequest request);
    Task<bool> ValidateUserAsync(string username, string password);
    string GenerateJwtToken(UserDto user);
    Task<LoginResponse> HandleGoogleOAuthAsync(string email, string name, string googleId, string? picture);
    Task<UserDto?> GetUserWithRolesAsync(Guid userId);
    Task<UpdateProfileResponse> UpdateProfileAsync(Guid userId, UpdateProfileRequest request);
    Task<UpdateAvatarResponse> UpdateAvatarAsync(Guid userId, string avatarUrl);
}
