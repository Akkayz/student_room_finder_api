using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using BCrypt.Net;

namespace student_room_finder_api.Services;

public class AuthService : IAuthService
{
    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;

    public AuthService(ApplicationDbContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request)
    {
        try
        {
            // Check if username already exists
            var existingUser = await _context.Users
                .FirstOrDefaultAsync(u => u.FullName == request.Username);
            
            if (existingUser != null)
            {
                return new RegisterResponse
                {
                    Success = false,
                    Message = "Tên đăng nhập đã tồn tại"
                };
            }

            // Check if email already exists (if provided)
            if (!string.IsNullOrEmpty(request.Email))
            {
                var existingEmail = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email == request.Email);
                
                if (existingEmail != null)
                {
                    return new RegisterResponse
                    {
                        Success = false,
                        Message = "Email đã được sử dụng"
                    };
                }
            }

            // Check if phone already exists (if provided)
            if (!string.IsNullOrEmpty(request.Phone))
            {
                var existingPhone = await _context.Users
                    .FirstOrDefaultAsync(u => u.Phone == request.Phone);
                
                if (existingPhone != null)
                {
                    return new RegisterResponse
                    {
                        Success = false,
                        Message = "Số điện thoại đã được sử dụng"
                    };
                }
            }

            // Hash password
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

            // Create new user
            var user = new User
            {
                FullName = !string.IsNullOrEmpty(request.FullName) ? request.FullName : request.Username,
                Email = request.Email,
                Phone = request.Phone,
                PasswordHash = passwordHash
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            // Assign default role (User)
            var userRole = new UserRole
            {
                UserId = user.Id,
                RoleId = 1 // User role
            };

            _context.UserRoles.Add(userRole);

            // Create profile
            var profile = new Profile
            {
                UserId = user.Id
            };

            _context.Profiles.Add(profile);
            await _context.SaveChangesAsync();

            // Get user with roles
            var userWithRoles = await GetUserWithRolesAsync(user.Id);
            var token = GenerateJwtToken(userWithRoles);

            return new RegisterResponse
            {
                Success = true,
                Message = "Đăng ký thành công",
                User = userWithRoles,
                Token = token
            };
        }
        catch (Exception ex)
        {
            return new RegisterResponse
            {
                Success = false,
                Message = $"Lỗi đăng ký: {ex.Message}"
            };
        }
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        try
        {
            // Find user by username (using FullName as username for now)
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.FullName == request.Username);

            if (user == null || string.IsNullOrEmpty(user.PasswordHash))
            {
                return new LoginResponse
                {
                    Success = false,
                    Message = "Tên đăng nhập hoặc mật khẩu không đúng"
                };
            }

            // Verify password
            if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            {
                return new LoginResponse
                {
                    Success = false,
                    Message = "Tên đăng nhập hoặc mật khẩu không đúng"
                };
            }

            // Get user with roles
            var userWithRoles = await GetUserWithRolesAsync(user.Id);
            var token = GenerateJwtToken(userWithRoles);

            return new LoginResponse
            {
                Success = true,
                Message = "Đăng nhập thành công",
                User = userWithRoles,
                Token = token
            };
        }
        catch (Exception ex)
        {
            return new LoginResponse
            {
                Success = false,
                Message = $"Lỗi đăng nhập: {ex.Message}"
            };
        }
    }

    public async Task<bool> ValidateUserAsync(string username, string password)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.FullName == username);

        if (user == null || string.IsNullOrEmpty(user.PasswordHash))
            return false;

        return BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
    }

    public string GenerateJwtToken(UserDto user)
    {
        var jwtSettings = _configuration.GetSection("JwtSettings");
        var secretKey = jwtSettings["SecretKey"] ?? "your-super-secret-key-that-is-at-least-32-characters-long";
        var issuer = jwtSettings["Issuer"] ?? "StudentRoomFinder";
        var audience = jwtSettings["Audience"] ?? "StudentRoomFinder";
        var expiryMinutes = int.Parse(jwtSettings["ExpiryMinutes"] ?? "60");

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Email, user.Email ?? ""),
            new Claim("full_name", user.FullName)
        };

        // Add role claims
        foreach (var role in user.Roles)
        {
            claims = claims.Append(new Claim(ClaimTypes.Role, role)).ToArray();
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expiryMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async Task<UserDto?> GetUserWithRolesAsync(Guid userId)
    {
        try
        {
            var user = await _context.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .Include(u => u.Profile)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
                return null;

            return new UserDto
            {
                Id = user.Id,
                Username = user.FullName, // Using FullName as username for now
                FullName = user.FullName,
                Email = user.Email,
                Phone = user.Phone,
                Picture = user.Profile?.AvatarUrl,
                CreatedAt = user.CreatedAt,
                Roles = user.UserRoles.Select(ur => ur.Role.Name).ToList()
            };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in GetUserWithRolesAsync: {ex.Message}");
            return null;
        }
    }

    private UserDto MapToUserDto(User user)
    {
        try
        {
            return new UserDto
            {
                Id = user.Id,
                Username = user.FullName,
                FullName = user.FullName,
                Email = user.Email,
                Phone = user.Phone,
                Picture = user.Profile?.AvatarUrl,
                CreatedAt = user.CreatedAt,
                Roles = user.UserRoles?.Select(ur => ur.Role.Name).ToList() ?? new List<string>()
            };
        }
        catch (Exception ex)
        {
            throw new Exception($"Error in MapToUserDto: {ex.Message}", ex);
        }
    }

    public async Task<LoginResponse> HandleGoogleOAuthAsync(string email, string name, string googleId, string? picture)
    {
        try
        {
            Console.WriteLine($"HandleGoogleOAuthAsync called with: email={email}, name={name}, googleId={googleId}, picture={picture}");
            // Check if user already exists with this Google ID
            var existingOAuth = await _context.UserOAuths
                .Include(uo => uo.User)
                .ThenInclude(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .Include(uo => uo.User)
                .ThenInclude(u => u.Profile)
                .FirstOrDefaultAsync(uo => uo.Provider == "Google" && uo.ProviderId == googleId);

            if (existingOAuth != null)
            {
                // User exists, always sync Google picture to profile
                if (!string.IsNullOrEmpty(picture))
                {
                    // Update OAuth avatar
                    if (existingOAuth.AvatarUrl != picture)
                    {
                        existingOAuth.AvatarUrl = picture;
                    }
                    
                    // Always sync to profile (create if not exists)
                    var userProfile = await _context.Profiles.FirstOrDefaultAsync(p => p.UserId == existingOAuth.UserId);
                    if (userProfile != null)
                    {
                        userProfile.AvatarUrl = picture;
                    }
                    else
                    {
                        // Create profile if it doesn't exist
                        var newProfile = new Profile
                        {
                            Id = Guid.NewGuid(),
                            UserId = existingOAuth.UserId,
                            AvatarUrl = picture
                        };
                        _context.Profiles.Add(newProfile);
                    }
                    
                    Console.WriteLine("Syncing Google avatar to profile...");
                    await _context.SaveChangesAsync();
                    Console.WriteLine("Avatar synced successfully");
                }

                var userDto = MapToUserDto(existingOAuth.User);
                var token = GenerateJwtToken(userDto);

                return new LoginResponse
                {
                    Success = true,
                    Message = "Đăng nhập Google thành công",
                    User = userDto,
                    Token = token
                };
            }

            // Check if user exists with this email
            var existingUser = await _context.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .Include(u => u.Profile)
                .FirstOrDefaultAsync(u => u.Email == email);

            if (existingUser != null)
            {
                // User exists with email but no Google OAuth, link them
                var userOAuth = new UserOAuth
                {
                    Id = Guid.NewGuid(),
                    UserId = existingUser.Id,
                    Provider = "Google",
                    ProviderId = googleId,
                    Email = email,
                    Name = name,
                    AvatarUrl = picture,
                    CreatedAt = DateTime.UtcNow
                };

                _context.UserOAuths.Add(userOAuth);

                // Update or create profile with Google picture
                var existingProfile = await _context.Profiles.FirstOrDefaultAsync(p => p.UserId == existingUser.Id);
                if (existingProfile != null)
                {
                    existingProfile.AvatarUrl = picture;
                }
                else
                {
                    var newProfile = new Profile
                    {
                        Id = Guid.NewGuid(),
                        UserId = existingUser.Id,
                        AvatarUrl = picture
                    };
                    _context.Profiles.Add(newProfile);
                }

                await _context.SaveChangesAsync();

                var userDto = MapToUserDto(existingUser);
                var token = GenerateJwtToken(userDto);

                return new LoginResponse
                {
                    Success = true,
                    Message = "Liên kết tài khoản Google thành công",
                    User = userDto,
                    Token = token
                };
            }

            // Create new user
            var newUser = new User
            {
                Id = Guid.NewGuid(),
                FullName = name,
                Email = email,
                CreatedAt = DateTime.UtcNow
            };

            _context.Users.Add(newUser);

            // Create profile
            var profile = new Profile
            {
                Id = Guid.NewGuid(),
                UserId = newUser.Id,
                AvatarUrl = picture
            };

            _context.Profiles.Add(profile);

            // Add default role (User)
            var userRole = new UserRole
            {
                UserId = newUser.Id,
                RoleId = 1 // User role
            };

            _context.UserRoles.Add(userRole);

                // Create Google OAuth record
                var newUserOAuth = new UserOAuth
                {
                    Id = Guid.NewGuid(),
                    UserId = newUser.Id,
                    Provider = "Google",
                    ProviderId = googleId,
                    Email = email,
                    Name = name,
                    AvatarUrl = picture,
                    CreatedAt = DateTime.UtcNow
                };

            _context.UserOAuths.Add(newUserOAuth);

            Console.WriteLine("Saving changes for new user...");
            await _context.SaveChangesAsync();
            Console.WriteLine("Changes saved successfully for new user");

            // Get user with roles for response
            var createdUser = await _context.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .Include(u => u.Profile)
                .FirstOrDefaultAsync(u => u.Id == newUser.Id);

            if (createdUser == null)
            {
                return new LoginResponse
                {
                    Success = false,
                    Message = "Lỗi khi tạo tài khoản mới"
                };
            }

            var newUserDto = MapToUserDto(createdUser);
            var newToken = GenerateJwtToken(newUserDto);

            return new LoginResponse
            {
                Success = true,
                Message = "Đăng ký và đăng nhập Google thành công",
                User = newUserDto,
                Token = newToken
            };
        }
        catch (Exception ex)
        {
            return new LoginResponse
            {
                Success = false,
                Message = $"Lỗi khi xử lý Google OAuth: {ex.Message}"
            };
        }
    }

    public async Task<UpdateProfileResponse> UpdateProfileAsync(Guid userId, UpdateProfileRequest request)
    {
        try
        {
            var user = await _context.Users
                .Include(u => u.Profile)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
            {
                return new UpdateProfileResponse
                {
                    Success = false,
                    Message = "Không tìm thấy người dùng"
                };
            }

            // Update User
            user.FullName = request.FullName;
            user.Email = request.Email;
            user.Phone = request.Phone;

            // Update or create Profile if needed
            if (user.Profile == null)
            {
                user.Profile = new Profile
                {
                    UserId = userId
                };
                _context.Profiles.Add(user.Profile);
            }

            await _context.SaveChangesAsync();

            var updatedUser = await GetUserWithRolesAsync(userId);

            return new UpdateProfileResponse
            {
                Success = true,
                Message = "Cập nhật thông tin thành công",
                User = updatedUser
            };
        }
        catch (Exception ex)
        {
            return new UpdateProfileResponse
            {
                Success = false,
                Message = $"Lỗi khi cập nhật thông tin: {ex.Message}"
            };
        }
    }

    public async Task<UpdateAvatarResponse> UpdateAvatarAsync(Guid userId, string avatarUrl)
    {
        try
        {
            var user = await _context.Users
                .Include(u => u.Profile)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
            {
                return new UpdateAvatarResponse
                {
                    Success = false,
                    Message = "Không tìm thấy người dùng"
                };
            }

            // Update or create Profile
            if (user.Profile == null)
            {
                user.Profile = new Profile
                {
                    UserId = userId,
                    AvatarUrl = avatarUrl
                };
                _context.Profiles.Add(user.Profile);
            }
            else
            {
                user.Profile.AvatarUrl = avatarUrl;
            }

            await _context.SaveChangesAsync();

            return new UpdateAvatarResponse
            {
                Success = true,
                Message = "Cập nhật avatar thành công",
                AvatarUrl = avatarUrl
            };
        }
        catch (Exception ex)
        {
            return new UpdateAvatarResponse
            {
                Success = false,
                Message = $"Lỗi khi cập nhật avatar: {ex.Message}"
            };
        }
    }
}
