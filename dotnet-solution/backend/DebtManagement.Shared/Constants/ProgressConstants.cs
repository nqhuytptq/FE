namespace DebtManagement.Shared.Constants;

public static class ProgressConstants
{
    public const string StatusActive = "active";
    public const string StatusCompleted = "completed";
    public const string StatusCancelled = "cancelled";

    // Tình trạng hiển thị, tính theo ngày hôm nay
    public const string StateOnTrack = "on_track";
    public const string StateDueSoon = "due_soon";
    public const string StateOverdue = "overdue";
    public const string StateCompleted = StatusCompleted;
    public const string StateCancelled = StatusCancelled;

    public const int DueSoonDays = 30;

    public static readonly int[] TermOptions = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 18, 24, 36];

    /// <summary>PQLN, các PKH và PGD xem toàn bộ, trừ cán bộ tác nghiệp PGD. PDV, PKT không dùng module này.</summary>
    public static bool CanView(string? role, string? deptCode)
        => string.Equals(role?.Trim(), WorkflowConstants.RoleAdmin, StringComparison.OrdinalIgnoreCase)
           || (!WorkflowConstants.IsPgdCounter(role, deptCode)
               && (IsPqln(deptCode) || WorkflowConstants.IsSalesDept(deptCode)));

    /// <summary>Chỉ nhân viên PQLN được tạo và cập nhật.</summary>
    public static bool CanManage(string? role, string? deptCode)
        => IsPqln(deptCode) && string.Equals(role?.Trim(), WorkflowConstants.RoleStaff, StringComparison.OrdinalIgnoreCase);

    public static string StateOf(string status, DateOnly dueDate, DateOnly today)
        => status != StatusActive ? status
            : dueDate < today ? StateOverdue
            : dueDate <= today.AddDays(DueSoonDays) ? StateDueSoon
            : StateOnTrack;

    public static string StateLabel(string state) => state switch
    {
        StateOverdue => "Quá hạn",
        StateDueSoon => "Sắp đến hạn",
        StateCompleted => "Hoàn tất",
        StateCancelled => "Đã hủy",
        _ => "Đang theo dõi"
    };

    private static bool IsPqln(string? deptCode)
        => string.Equals(deptCode?.Trim(), WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase);
}
