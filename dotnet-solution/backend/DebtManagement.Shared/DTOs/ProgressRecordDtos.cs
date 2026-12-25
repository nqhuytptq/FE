namespace DebtManagement.Shared.DTOs;

public sealed record ProgressRecordDto(
    Guid Id, string CustomerName, string CustomerCif, string RecordName,
    DateOnly StartDate, int TermMonths, DateOnly DueDate, string? Notes,
    string Status, string State, int DaysLeft,
    Guid? SourceDocumentId, string? SourceDocumentNumber, string? SourceDepartmentCode,
    string CreatedByName, DateTime CreatedAt, DateTime UpdatedAt,
    DateTime? ClosedAt, string? ClosedByName, string? CloseReason);

public sealed record ProgressRecordLogDto(string Action, string? Detail, string PerformedByName, DateTime CreatedAt);

/// <summary>Một dòng hồ sơ tiến độ khi tạo mới (thủ công hoặc từ hồ sơ nợ).</summary>
public sealed class ProgressRecordLine
{
    public string RecordName { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public int TermMonths { get; set; }
    public string? Notes { get; set; }
}

public sealed class CreateProgressRecordsRequest
{
    public string CustomerName { get; set; } = "";
    public string CustomerCif { get; set; } = "";
    public List<ProgressRecordLine> Lines { get; set; } = [];
}

public sealed class UpdateProgressRecordRequest
{
    public string CustomerName { get; set; } = "";
    public string CustomerCif { get; set; } = "";
    public string RecordName { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public int TermMonths { get; set; }
    public string? Notes { get; set; }

    /// <summary>Bắt buộc khi hạn thay đổi.</summary>
    public string? Reason { get; set; }

    /// <summary>Bản đang mở trên màn hình; khác với DB nghĩa là người khác vừa cập nhật.</summary>
    public DateTime ExpectedUpdatedAt { get; set; }
}
