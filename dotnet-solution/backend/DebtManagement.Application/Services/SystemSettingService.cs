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

    /// <summary>
    /// Bật/tắt bước PDV (hoặc tác nghiệp PGD) chuyển hồ sơ sang PKT, dùng chung cho luồng tiêu chuẩn, PKH → PDV và nội bộ PGD.
    /// Mặc định TẮT từ 25/12/2026 theo yêu cầu của Phòng KT; code của bước PKT được giữ nguyên để bật lại khi cần.
    /// <para>TẮT: đủ chứng từ nợ là hồ sơ tự Hoàn tất, không chuyển PKT được, không tính KPI PDV → PKT.
    /// Hồ sơ còn dở ở bước PKT: PDV bấm "Lưu tại PDV"; hồ sơ PKT đang giữ thì PKT xử lý nốt.</para>
    /// <para>BẬT: đủ chứng từ thì chờ PDV xử lý bước cuối (tiêu chuẩn: chuyển PKT; PKH → PDV và nội bộ PGD: lưu tại phòng hoặc chuyển PKT).
    /// KPI chỉ tính hồ sơ vào bước này từ ngày bật, không tính trễ ngược.</para>
    /// <para>Nơi dùng: DebtItemVerificationService.TryAutoCompleteDocumentAsync; DebtWorkflowService (đi bút toán, chuyển PKT, lưu tại PDV);
    /// KpiCalculationService.ResolvePktStageStart; DTO PktTransferEnabled cho màn hình hồ sơ; trang KpiAdmin, SupReportView và SystemSettings.</para>
    /// </summary>
    public const string PktTransferEnabledKey = "PktTransferEnabled";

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

    public async Task<bool> IsPktTransferEnabledAsync()
        => (await GetPktTransferSettingAsync()).Enabled;

    public async Task<PktTransferSettingInfo> GetPktTransferSettingAsync()
    {
        var setting = await repo.GetByKeyAsync(PktTransferEnabledKey);
        var enabled = setting != null && bool.TryParse(setting.Value, out var parsed) && parsed;
        return new PktTransferSettingInfo(enabled, enabled ? setting!.UpdatedAt : null, setting?.UpdatedAt, setting?.UpdatedByUserName);
    }

    public async Task SetPktTransferEnabledAsync(bool enabled, Guid actorUserId)
    {
        var actorName = await EnsureAdminAndGetNameAsync(actorUserId);

        // Lưu lại khi không đổi gì sẽ làm lệch ngày bật (mốc bắt đầu tính KPI) nên bỏ qua.
        if (await IsPktTransferEnabledAsync() == enabled) return;

        await repo.UpsertAsync(new SystemSetting
        {
            Key = PktTransferEnabledKey,
            Value = enabled ? "true" : "false",
            Description = "Chuyển hồ sơ sang PKT khi đủ chứng từ (true = có bước PKT, false = tự hoàn tất tại PDV)",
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
