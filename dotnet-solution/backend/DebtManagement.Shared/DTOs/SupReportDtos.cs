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
    bool IsPaid
);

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