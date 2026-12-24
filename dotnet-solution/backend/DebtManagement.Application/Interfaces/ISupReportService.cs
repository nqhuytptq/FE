using DebtManagement.Shared.DTOs;

namespace DebtManagement.Application.Interfaces;

public interface ISupReportService
{
    /// <summary>Hạn bổ sung của các chứng từ mà người dùng được xem, tra theo mã chứng từ.</summary>
    Task<IReadOnlyDictionary<Guid, DebtDueInfo>> GetVisibleDueInfosAsync(IReadOnlyCollection<Guid> documentIds, Guid currentUserId);

    Task<SupOriginatedDebtReportDto> GetPkhSupReportAsync(Guid currentUserId);
    Task<SupPqlnFullReportDto> GetPqlnSupReportAsync(Guid currentUserId);
    Task<SupPdvFullReportDto> GetPdvSupReportAsync(Guid currentUserId);
    /// <summary>Hồ sơ nội bộ PGD do bộ phận Tác nghiệp tiếp nhận, trong phạm vi người xem được phép thấy.</summary>
    Task<SupPdvFullReportDto> GetPgdCounterSupReportAsync(Guid currentUserId, string? pgdCode = null);
}