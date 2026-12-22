using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.Constants;

namespace DebtManagement.Application.Services;

public class SystemSettingService(
    ISystemSettingRepository repo,
    IUserRepository users) : ISystemSettingService
{
    public const string AllowMultipleDebtItemsKey = "AllowMultipleDebtItems";
    public const string RequireDebtItemOnCreateKey = "RequireDebtItemOnCreate";

    public async Task<bool> IsMultipleDebtItemsAllowedAsync()
    {
        var setting = await repo.GetByKeyAsync(AllowMultipleDebtItemsKey);
        return setting != null && bool.TryParse(setting.Value, out var allowed) && allowed;
    }

    public async Task<DebtItemModeSettingInfo> GetDebtItemModeSettingAsync()
    {
        var setting = await repo.GetByKeyAsync(AllowMultipleDebtItemsKey);
        var allowed = setting != null && bool.TryParse(setting.Value, out var parsed) && parsed;
        return new DebtItemModeSettingInfo(allowed, setting?.UpdatedAt, setting?.UpdatedByUserName);
    }

    public async Task SetMultipleDebtItemsAllowedAsync(bool allowMultiple, Guid actorUserId)
    {
        var actorName = await EnsureAdminAndGetNameAsync(actorUserId);

        await repo.UpsertAsync(new SystemSetting
        {
            Key = AllowMultipleDebtItemsKey,
            Value = allowMultiple ? "true" : "false",
            Description = "Cho phép thêm nhiều chứng từ nợ trên cùng một hồ sơ (true = nhiều CTN, false = tối đa 1 CTN)",
            UpdatedAt = DateTime.UtcNow,
            UpdatedByUserName = actorName
        });
    }

    public async Task<bool> IsDebtItemRequiredOnCreateAsync()
    {
        var setting = await repo.GetByKeyAsync(RequireDebtItemOnCreateKey);
        return setting != null && bool.TryParse(setting.Value, out var required) && required;
    }

    public async Task<RequireDebtItemSettingInfo> GetRequireDebtItemSettingAsync()
    {
        var setting = await repo.GetByKeyAsync(RequireDebtItemOnCreateKey);
        var required = setting != null && bool.TryParse(setting.Value, out var parsed) && parsed;
        return new RequireDebtItemSettingInfo(required, setting?.UpdatedAt, setting?.UpdatedByUserName);
    }

    public async Task SetRequireDebtItemOnCreateAsync(bool requireDebtItem, Guid actorUserId)
    {
        var actorName = await EnsureAdminAndGetNameAsync(actorUserId);

        await repo.UpsertAsync(new SystemSetting
        {
            Key = RequireDebtItemOnCreateKey,
            Value = requireDebtItem ? "true" : "false",
            Description = "Bắt buộc chọn Có chứng từ nợ kèm theo khi tạo hồ sơ mới (true = bắt buộc, false = không bắt buộc)",
            UpdatedAt = DateTime.UtcNow,
            UpdatedByUserName = actorName
        });
    }

    private async Task<string> EnsureAdminAndGetNameAsync(Guid actorUserId)
    {
        var actor = await users.GetFreshByIdAsync(actorUserId);
        if (actor == null || !actor.IsActive
            || !string.Equals(actor.Role, WorkflowConstants.RoleAdmin, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Chỉ quản trị viên (Admin) mới có quyền thay đổi cài đặt hệ thống.");
        }

        return actor.Name;
    }
}
