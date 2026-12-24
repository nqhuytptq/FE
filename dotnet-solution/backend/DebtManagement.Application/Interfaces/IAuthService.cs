using DebtManagement.Shared.DTOs;

namespace DebtManagement.Application.Interfaces;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(string email, string password);
}

public interface IUserService
{
    Task<IReadOnlyList<AppUserDto>> GetAllAsync();
    Task<IReadOnlyList<AppUserDto>> GetActiveAsync();
    Task<AppUserDto?> GetByIdAsync(Guid id);
    Task<AppUserDto> CreateAsync(CreateUserRequest request);
    Task<AppUserDto> UpdateAsync(Guid id, UpdateUserRequest request);
    /// <summary>Hồ sơ dở dang sẽ vướng nếu đổi vai trò / phòng ban / khóa tài khoản; null nếu không có.</summary>
    Task<string?> GetChangeWarningAsync(Guid id, UpdateUserRequest request);
}