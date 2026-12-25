namespace DebtManagement.Application.Interfaces;

public record DebtItemModeSettingInfo(
    bool AllowMultipleDebtItems,
    DateTime? UpdatedAt,
    string? UpdatedByUserName);

public record RequireDebtItemSettingInfo(
    bool RequireDebtItemOnCreate,
    DateTime? UpdatedAt,
    string? UpdatedByUserName);

/// <summary>EnabledSince: thời điểm bật gần nhất, null khi đang tắt.</summary>
public record PktTransferSettingInfo(
    bool Enabled,
    DateTime? EnabledSince,
    DateTime? UpdatedAt,
    string? UpdatedByUserName);

public interface ISystemSettingService
{
    Task<bool> IsMultipleDebtItemsAllowedAsync();
    Task<DebtItemModeSettingInfo> GetDebtItemModeSettingAsync();
    Task SetMultipleDebtItemsAllowedAsync(bool allowMultiple, Guid actorUserId);

    Task<bool> IsDebtItemRequiredOnCreateAsync();
    Task<RequireDebtItemSettingInfo> GetRequireDebtItemSettingAsync();
    Task SetRequireDebtItemOnCreateAsync(bool requireDebtItem, Guid actorUserId);

    Task<bool> IsPktTransferEnabledAsync();
    Task<PktTransferSettingInfo> GetPktTransferSettingAsync();
    Task SetPktTransferEnabledAsync(bool enabled, Guid actorUserId);
}
