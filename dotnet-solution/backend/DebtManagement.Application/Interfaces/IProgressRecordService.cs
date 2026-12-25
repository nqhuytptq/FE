using DebtManagement.Domain.Entities;
using DebtManagement.Shared.DTOs;

namespace DebtManagement.Application.Interfaces;

public interface IProgressRecordRepository
{
    Task<IReadOnlyList<ProgressRecord>> GetAllAsync();
    Task<IReadOnlyList<ProgressRecord>> GetByDocumentAsync(Guid documentId);

    /// <summary>Số hồ sơ đang theo dõi có hạn từ ngày cho trước trở về trước (gồm cả quá hạn).</summary>
    Task<int> CountActiveDueByAsync(DateOnly date);

    /// <summary>Khóa dòng đến hết transaction rồi đọc bản mới nhất.</summary>
    Task<ProgressRecord?> GetForUpdateAsync(Guid id);
    Task<IReadOnlyList<ProgressRecordLog>> GetLogsAsync(Guid id);

    /// <summary>Tên khách hàng mới nhất đã dùng với CIF này trong hệ thống.</summary>
    Task<string?> FindCustomerNameAsync(string cif);
    Task AddAsync(IEnumerable<ProgressRecord> records);
    Task SaveAsync(ProgressRecord record, ProgressRecordLog log);
}

public interface IProgressRecordService
{
    Task<IReadOnlyList<ProgressRecordDto>> GetAllAsync(Guid userId);
    Task<IReadOnlyList<ProgressRecordDto>> GetByDocumentAsync(Guid documentId, Guid userId);
    Task<IReadOnlyList<ProgressRecordLogDto>> GetLogsAsync(Guid id, Guid userId);

    /// <summary>Số hồ sơ sắp đến hạn và quá hạn để hiện trên menu; không có quyền xem thì trả về 0.</summary>
    Task<int> CountNeedingAttentionAsync(Guid userId);
    Task<string?> FindCustomerNameAsync(string cif, Guid userId);

    Task CreateAsync(CreateProgressRecordsRequest request, Guid userId);

    /// <summary>
    /// PQLN hoàn tất xử lý hồ sơ nợ và tạo hồ sơ tiến độ trong cùng một transaction:
    /// chuyển không thành công thì không tạo, tạo lỗi thì không chuyển.
    /// </summary>
    Task SubmitPqlnWithProgressAsync(Guid documentId, string? submitNote, CreateProgressRecordsRequest request, Guid userId);

    Task UpdateAsync(Guid id, UpdateProgressRecordRequest request, Guid userId);
    Task CompleteAsync(Guid id, string? note, Guid userId);
    Task CancelAsync(Guid id, string reason, Guid userId);
}
