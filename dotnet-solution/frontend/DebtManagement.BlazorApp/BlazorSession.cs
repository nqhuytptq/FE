using System.Text.Json;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using DebtManagement.Application.Interfaces;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace DebtManagement.BlazorApp;

public sealed class BlazorSession(IAuthService authService, IUserService userService, ProtectedLocalStorage storage, IServiceScopeFactory scopeFactory)
{
    private const string StorageKey = "vcb-current-user";
    public AppUserDto? CurrentUser { get; private set; }
    public bool IsInitialized { get; private set; }
    public bool IsAuthenticated => CurrentUser != null;
    public event Action? OnChange;

    /// <summary>Báo cho menu cập nhật lại số hồ sơ tiến độ cần chú ý.</summary>
    public void NotifyChanged() => OnChange?.Invoke();

    public async Task InitializeAsync()
    {
        if (IsInitialized)
        {
            await RefreshAsync(); // chuyển trang trong cùng phiên: kiểm tra lại tài khoản
            return;
        }
        try
        {
            var stored = await storage.GetAsync<AppUserDto>(StorageKey);
            if (stored.Success && stored.Value != null)
            {
                // Luôn đọc lại tài khoản từ DB: tài khoản bị khóa/xóa sẽ bị đăng xuất,
                // quyền và phòng ban luôn lấy theo dữ liệu mới nhất thay vì bản lưu ở trình duyệt.
                var fresh = await userService.GetByIdAsync(stored.Value.Id);
                if (fresh != null && fresh.IsActive)
                {
                    CurrentUser = fresh;
                    await storage.SetAsync(StorageKey, fresh);
                }
                else
                {
                    CurrentUser = null;
                    await storage.DeleteAsync(StorageKey);
                }
            }
        }
        catch
        {
            CurrentUser = null;
        }
        finally
        {
            IsInitialized = true;
            OnChange?.Invoke();
        }
    }

    /// <summary>
    /// Đọc lại tài khoản từ DB trong phiên đang mở: bị khóa/xóa thì đăng xuất, đổi quyền/phòng thì áp dụng ngay.
    /// Dùng scope riêng vì DbContext của phiên có thể đang được component khác sử dụng.
    /// </summary>
    public async Task RefreshAsync()
    {
        if (CurrentUser == null) return;

        using var scope = scopeFactory.CreateScope();
        var fresh = await scope.ServiceProvider.GetRequiredService<IUserService>().GetByIdAsync(CurrentUser.Id);
        if (fresh is not { IsActive: true })
        {
            await LogoutAsync();
            return;
        }
        if (fresh == CurrentUser) return;

        CurrentUser = fresh;
        OnChange?.Invoke();
    }

    /// <summary>Dùng trước thao tác quản trị người dùng/phòng ban (các service này không tự kiểm tra quyền).</summary>
    public async Task EnsureAdminAsync()
    {
        await RefreshAsync();
        if (CurrentUser?.Role != WorkflowConstants.RoleAdmin)
            throw new UnauthorizedAccessException("Tài khoản đã bị khóa hoặc không còn quyền Quản trị viên.");
    }

    public async Task<string?> LoginAsync(string email, string password)
    {
        try
        {
            var result = await authService.LoginAsync(email, password);
            CurrentUser = result?.User;
            if (CurrentUser != null)
                await storage.SetAsync(StorageKey, CurrentUser);
            OnChange?.Invoke();
            return result == null ? "Email hoặc mật khẩu không đúng" : null;
        }
        catch (Exception ex)
        {
            CurrentUser = null;
            return $"Không thể đăng nhập: {ex.Message}";
        }
    }

    public async Task LogoutAsync()
    {
        CurrentUser = null;
        try { await storage.DeleteAsync(StorageKey); } catch { }
        OnChange?.Invoke();
    }
}

