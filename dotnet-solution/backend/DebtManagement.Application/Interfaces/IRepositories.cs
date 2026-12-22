using DebtManagement.Domain.Entities;
using DebtManagement.Shared.DTOs;

namespace DebtManagement.Application.Interfaces;

public interface IDebtDocumentRepository
{
    Task<DebtDocument?> GetByIdAsync(Guid id);
    Task<bool> TryTakePqlnOwnershipAsync(Guid id, Guid staffUserId, DateTime receivedAt);
    Task<bool> TryTakePdvOwnershipAsync(Guid id, Guid staffUserId, DateTime receivedAt);
    Task<DebtDocument?> GetDetailByIdAsync(Guid id);

    /// <summary>Đọc hồ sơ để hiển thị: luôn lấy dữ liệu mới nhất từ DB, không dùng để ghi lại.</summary>
    Task<DebtDocument?> GetDetailForReadAsync(Guid id);

    /// <summary>
    /// Khóa dòng hồ sơ đến hết transaction. Phải gọi đầu transaction, trước khi đọc hồ sơ:
    /// các thao tác trên cùng hồ sơ chạy lần lượt và luôn kiểm tra trên trạng thái mới nhất.
    /// </summary>
    Task LockForUpdateAsync(Guid id);
    Task<IReadOnlyList<DebtDocument>> GetAllAsync(
        string? status = null, Guid? departmentId = null, string? search = null);
    Task<IReadOnlyList<CirculationHistory>> GetHistoryAsync(Guid documentId);
    Task<IReadOnlyList<DocumentEditLog>> GetEditLogsAsync(Guid documentId);
    Task<IReadOnlyList<DebtItem>> GetDebtItemsAsync(Guid documentId);
    Task AddAsync(DebtDocument document);
    Task UpdateAsync(DebtDocument document);
    Task DeleteAsync(Guid id);
    Task AddCirculationEntryAsync(CirculationHistory entry);
    Task AddEditLogAsync(DocumentEditLog log);
    Task AddDebtItemsAsync(IEnumerable<DebtItem> items);
    Task RemoveDebtItemsAsync(Guid documentId);
    Task UpdateDebtItemAsync(DebtItem item);
    Task DeleteDebtItemAsync(Guid itemId);

    /// <summary>
    /// Chạy toàn bộ thao tác trong một transaction DB: lỗi giữa chừng sẽ rollback hết
    /// (trạng thái hồ sơ, chứng từ nợ và lịch sử luân chuyển luôn khớp nhau).
    /// Nếu đang ở trong một transaction thì chạy luôn trong transaction đó.
    /// </summary>
    Task ExecuteInTransactionAsync(Func<Task> action);
    Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action);
}

public interface IDepartmentRepository
{
    Task<List<Department>> GetAllAsync();
    Task<Department?> GetByIdAsync(Guid id);
    Task<Department?> GetByCodeAsync(string code);

    Task<List<DepartmentDto>> GetAllWithStatsAsync(string? keyword = null);
    Task<bool> ExistsByCodeAsync(string code, Guid? excludeId = null);
    Task<bool> ExistsByNameAsync(string name, Guid? excludeId = null);
    Task<string?> GetDeleteBlockerReasonAsync(Guid id);
    Task<Department> AddAsync(Department department);
    Task UpdateAsync(Department department);
    Task DeleteAsync(Department department);
}

public interface IUserRepository
{
    Task<IReadOnlyList<AppUser>> GetAllAsync();
    Task<IReadOnlyList<AppUser>> GetActiveAsync();
    Task<IReadOnlyList<AppUser>> GetByDepartmentAsync(Guid departmentId);
    Task<AppUser?> GetByIdAsync(Guid id);

    /// <summary>Đọc thẳng từ DB để kiểm tra quyền: tài khoản vừa bị khóa/đổi quyền có hiệu lực ngay.</summary>
    Task<AppUser?> GetFreshByIdAsync(Guid id);

    /// <summary>Đọc bản mới nhất từ DB để sửa rồi gọi <see cref="UpdateAsync"/>.</summary>
    Task<AppUser?> GetForUpdateAsync(Guid id);
    Task<AppUser?> GetByEmailAsync(string email);
    Task AddAsync(AppUser user);
    Task UpdateAsync(AppUser user);
}

