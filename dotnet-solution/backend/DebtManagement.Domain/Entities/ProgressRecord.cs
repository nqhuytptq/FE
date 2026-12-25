namespace DebtManagement.Domain.Entities;

/// <summary>
/// Hồ sơ tiến độ do PQLN theo dõi: độc lập với luồng, SLA và KPI của hồ sơ văn bản nợ.
/// Tên người và số văn bản gốc được lưu lại nên xóa hồ sơ nợ / tài khoản không làm mất thông tin.
/// </summary>
public class ProgressRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerCif { get; set; } = string.Empty;
    public string RecordName { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public int TermMonths { get; set; }
    public DateOnly DueDate { get; set; }               // StartDate + TermMonths, theo ngày lịch
    public string? Notes { get; set; }
    public string Status { get; set; } = "active";      // "active" | "completed" | "cancelled"

    // Hồ sơ văn bản nợ gốc (null = tạo thủ công). Không đặt khóa ngoại: xóa hồ sơ nợ vẫn giữ hồ sơ tiến độ.
    public Guid? SourceDocumentId { get; set; }
    public string? SourceDocumentNumber { get; set; }
    public string? SourceDepartmentCode { get; set; }

    public Guid CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ClosedAt { get; set; }             // Hoàn tất hoặc hủy
    public string? ClosedByName { get; set; }
    public string? CloseReason { get; set; }

    public ICollection<ProgressRecordLog> Logs { get; set; } = [];
}

public class ProgressRecordLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProgressRecordId { get; set; }
    public string Action { get; set; } = string.Empty;  // Tên thao tác hiển thị: Tạo, Gia hạn, Chỉnh sửa, Hoàn tất, Hủy
    public string? Detail { get; set; }
    public Guid PerformedByUserId { get; set; }
    public string PerformedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ProgressRecord? ProgressRecord { get; set; }
}
