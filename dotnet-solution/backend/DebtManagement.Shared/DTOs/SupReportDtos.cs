namespace DebtManagement.Shared.DTOs;

public record SupDebtItemReportRow(
    Guid DocumentId,
    string DocumentNumber,
    string CustomerName,
    string? CustomerCif,
    string CustomerType,
    string WorkflowType,
    string DocumentStatus,
    string IssueDate,
    Guid ItemId,
    string ItemName,
    int Quantity,
    string SourceDepartmentCode,
    string CreatedByName,
    string OwedToDepartment,
    string OwedToHandlerName,
    bool IsSupplemented,
    DateTime? SupplementedAt,
    bool IsVerified,
    DateTime? VerifiedAt,
    bool IsPaid,
    DebtDueInfo Due
);

public static class DebtDueStates
{
    public const string Overdue = "overdue";
    public const string DueSoon = "due_soon";
    public const string InTerm = "in_term";
    public const string WaitingPkh = "waiting_pkh";
    public const string NotStarted = "not_started";
    public const string DoneOnTime = "done_on_time";
    public const string DoneLate = "done_late";
}

/// <summary>Hạn bổ sung của một chứng từ nợ.</summary>
/// <param name="Days">Số ngày làm việc trễ (Overdue, DoneLate) hoặc còn lại (DueSoon, InTerm).</param>
public record DebtDueInfo(string State, DateOnly? DueDate, int Days, string? Note)
{
    public int LateDays => State is DebtDueStates.Overdue or DebtDueStates.DoneLate ? Days : 0;

    public string Label => State switch
    {
        // Hạn rơi vào thứ Sáu mà hôm nay là thứ Bảy: đã qua hạn nhưng chưa có ngày làm việc nào trễ
        DebtDueStates.Overdue => Days > 0 ? $"Trễ {Days} ngày" : "Đã qua hạn",
        DebtDueStates.DueSoon => Days > 0 ? $"Sắp đến hạn · Còn {Days} ngày" : "Đến hạn hôm nay",
        DebtDueStates.InTerm => $"Còn {Days} ngày",
        DebtDueStates.DoneOnTime => "Đúng hạn",
        DebtDueStates.DoneLate => $"Trễ {Days} ngày",
        _ => "Chưa tính hạn"
    };

    public string FullText => string.IsNullOrEmpty(Note) ? Label : $"{Label} — {Note}";

    /// <summary>Thứ tự ưu tiên: quá hạn, sắp đến hạn, còn hạn, chưa tính hạn, rồi đến đã bổ sung.</summary>
    public int SortRank => State switch
    {
        DebtDueStates.Overdue => 0,
        DebtDueStates.DueSoon => 1,
        DebtDueStates.InTerm => 2,
        DebtDueStates.WaitingPkh => 3,
        DebtDueStates.NotStarted => 4,
        _ => 5
    };
}

public record SupOriginatedDebtReportDto(
    string DepartmentCode,
    int TotalItems,
    int TotalQuantity,
    int PaidItemsCount,
    int PaidQuantity,
    int PendingVerifyItemsCount,
    int PendingVerifyQuantity,
    int UnpaidNotSupplementedItemsCount,
    int UnpaidNotSupplementedQuantity,
    List<SupDebtItemReportRow> UnpaidItems,
    List<SupDebtItemReportRow> PaidItems
);

public record PqlnReceivedDocumentReportRow(
    Guid DocumentId,
    string DocumentNumber,
    string CustomerName,
    string? CustomerCif,
    string CustomerType,
    string WorkflowType,
    string DocumentStatus,
    string IssueDate,
    string PkhCreatorName,
    string PqlnReceiverName,
    int TotalPkhItems,
    int TotalPkhQuantity,
    int PaidPkhQuantity,
    int UnpaidPkhQuantity,
    List<SupDebtItemReportRow> Items
);

public record PqlnReceivedReportDto(
    int TotalDocuments,
    int TotalPkhDebtItems,
    int TotalPkhDebtQuantity,
    int PaidQuantity,
    int UnpaidQuantity,
    List<PqlnReceivedDocumentReportRow> Documents
);

public record SupPqlnFullReportDto(
    PqlnReceivedReportDto ReceivedFromPkh,
    SupOriginatedDebtReportDto OriginatedToPdv
);

public record PdvDocumentSummaryRow(
    Guid DocumentId,
    string DocumentNumber,
    string CustomerName,
    string? CustomerCif,
    string CustomerType,
    string WorkflowType,
    string DocumentStatus,
    string IssueDate,
    string PkhCreatorName,
    string PqlnHandlerName,
    string PdvReceiverName,
    int PkhTotalQuantity,
    int PkhPaidQuantity,
    int PkhUnpaidQuantity,
    int PqlnTotalQuantity,
    int PqlnPaidQuantity,
    int PqlnUnpaidQuantity
);

public record SupPdvFullReportDto(
    int TotalDocuments,
    int DocumentsWithUnpaidDebt,
    int DocumentsFullyPaidOrNoDebt,
    int PkhTotalQuantity,
    int PkhPaidQuantity,
    int PkhUnpaidQuantity,
    int PqlnTotalQuantity,
    int PqlnPaidQuantity,
    int PqlnUnpaidQuantity,
    List<PdvDocumentSummaryRow> Documents,
    List<SupDebtItemReportRow> PkhDebtItems,
    List<SupDebtItemReportRow> PqlnDebtItems
);