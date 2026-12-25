namespace DebtManagement.Shared.DTOs;

public record DepartmentDto(Guid Id, string Name, string Code, string? Description, int SortOrder, int UserCount = 0);
public record AppUserDto(Guid Id, string Name, string Email, string Role, Guid? DepartmentId, string? DepartmentName, string? DepartmentCode, bool IsActive, DateTime CreatedAt);
public record CreateUserRequest(string Name, string Email, string Password, Guid DepartmentId, string Role);
public record UpdateUserRequest(string Name, Guid DepartmentId, string Role, bool IsActive, string? Password);
public record LoginRequest(string Email, string Password);
public record LoginResponse(string Token, AppUserDto User);

public record DebtItemDto(
    Guid Id,
    Guid DebtDocumentId,
    string ItemName,
    int Quantity,
    bool IsSupplemented,
    DateTime? SupplementedAt,
    Guid? SupplementedByUserId,
    string? SupplementedByUserName,
    string? Notes,
    Guid? SourceDepartmentId,
    string? SourceDepartmentName,
    string? SourceDepartmentCode,
    Guid? CreatedByUserId,
    string? CreatedByUserName,
    DateTime CreatedAt,
    bool IsVerifiedByPqln = false,
    DateTime? PqlnVerifiedAt = null,
    Guid? PqlnVerifiedByUserId = null,
    string? PqlnVerifiedByUserName = null,
    bool IsVerifiedByPdv = false,
    DateTime? PdvVerifiedAt = null,
    Guid? PdvVerifiedByUserId = null,
    string? PdvVerifiedByUserName = null,
    string? LastRejectReason = null,
    DateTime? RejectedAt = null,
    Guid? RejectedByUserId = null,
    string? RejectedByUserName = null,
    string? RejectedByDepartmentCode = null,
    Guid? TargetDepartmentId = null,
    string? TargetDepartmentName = null,
    string? TargetDepartmentCode = null,
    Guid? BorrowedFromItemId = null);

public record SupplementItemsRequest(List<Guid> SupplementedItemIds, string? Notes);
public record AddDebtItemsRequest(List<CreateDebtItemRequest> Items, string? Notes);
public record UpdateDebtItemRequest(string ItemName, int Quantity = 1, string? Notes = null, string? TargetDepartmentCode = null);

public record DebtDocumentDto(
    Guid Id,
    string DocumentNumber,
    string CustomerName,
    string? CustomerCif,
    string CustomerType,
    string WorkflowType,
    string IssueDate,
    Guid? CurrentDepartmentId,
    string? CurrentDepartmentName,
    string? CurrentDepartmentCode,
    string Status,
    string Priority,
    string? Notes,
    bool HasDebtDocuments,
    Guid? CreatedByUserId,
    string? CreatedByUserName,
    Guid? PqlnReceiverId,
    string? PqlnReceiverName,
    DateTime? PqlnReceivedAt,
    Guid? PdvReceiverId,
    string? PdvReceiverName,
    DateTime? PdvReceivedAt,
    DateTime? EntryPostedAt,
    DateTime? CompletedAt,
    int TotalDebtItems,
    int SupplementedDebtItems,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? ReturnReason = null,
    DateTime? ReturnedAt = null,
    Guid? ReturnedByUserId = null,
    string? ReturnedByUserName = null,
    string? ReturnedFromDepartmentCode = null,
    string? OriginDepartmentCode = null,
    string? OriginDepartmentName = null,
    Guid? PdvFinalVerifierId = null,
    string? PdvFinalVerifierName = null,
    DateTime? PktTransferredAt = null,
    DateTime? PktConfirmedAt = null,
    string? PktRejectReason = null,
    DateTime? PktRejectedAt = null,
    string? PktRejectedByName = null,
    Guid? PktReceiverId = null,
    string? PktReceiverName = null,
    DateTime? PktReceivedAt = null,
    IReadOnlyList<DebtItemPreviewDto>? DebtItemPreviews = null,
    // Cài đặt hệ thống lúc tải: có bước chuyển hồ sơ sang PKT hay không
    bool PktTransferEnabled = false);

public record DebtItemPreviewDto(
    string Name,
    int Quantity,
    string Label,
    string Tone,
    Guid ItemId,
    string SourceCode,
    string TargetCode,
    DateTime? SupplementedAt,
    DateTime? VerifiedAt,
    string? RejectReason);

public record DebtDocumentDetailDto(
    Guid Id,
    string DocumentNumber,
    string CustomerName,
    string? CustomerCif,
    string CustomerType,
    string WorkflowType,
    string IssueDate,
    Guid? CurrentDepartmentId,
    string? CurrentDepartmentName,
    string? CurrentDepartmentCode,
    string Status,
    string Priority,
    string? Notes,
    bool HasDebtDocuments,
    Guid? CreatedByUserId,
    string? CreatedByUserName,
    DateTime CreatedAt,
    DateTime? SupPkhApprovedAt,
    Guid? SupPkhApproverId,
    string? SupPkhApproverName,
    Guid? PqlnReceiverId,
    string? PqlnReceiverName,
    DateTime? PqlnReceivedAt,
    DateTime? SupPqlnApprovedAt,
    Guid? SupPqlnApproverId,
    string? SupPqlnApproverName,
    Guid? PdvReceiverId,
    string? PdvReceiverName,
    DateTime? PdvReceivedAt,
    DateTime? EntryPostedAt,
    Guid? EntryPostedById,
    string? EntryPostedByName,
    DateTime? SupPdvApprovedEntryAt,
    Guid? SupPdvEntryApproverId,
    string? SupPdvEntryApproverName,
    DateTime? CompletedAt,
    Guid? CompletedByUserId,
    string? CompletedByUserName,
    DateTime UpdatedAt,
    IReadOnlyList<DebtItemDto> DebtItems,
    IReadOnlyList<CirculationHistoryDto> CirculationHistory,
    IReadOnlyList<EditLogDto> EditLogs,
    string? ReturnReason = null,
    DateTime? ReturnedAt = null,
    Guid? ReturnedByUserId = null,
    string? ReturnedByUserName = null,
    string? ReturnedFromDepartmentCode = null,
    int HiddenDebtItemsCount = 0,
    string? OriginDepartmentCode = null,
    string? OriginDepartmentName = null,
    Guid? PdvFinalVerifierId = null,
    string? PdvFinalVerifierName = null,
    DateTime? PktTransferredAt = null,
    string? PktTransferredByName = null,
    DateTime? PktConfirmedAt = null,
    string? PktConfirmedByName = null,
    string? PktRejectReason = null,
    DateTime? PktRejectedAt = null,
    string? PktRejectedByName = null,
    Guid? PktReceiverId = null,
    string? PktReceiverName = null,
    DateTime? PktReceivedAt = null,
    bool PktTransferEnabled = false);
public record CirculationHistoryDto(
    Guid Id, Guid? FromDepartmentId, string? FromDepartmentName,
    Guid? ToDepartmentId, string? ToDepartmentName,
    string Action, string? StatusAfter,
    Guid? PerformedByUserId, string? PerformedByUserName,
    string? Notes, DateTime CreatedAt);

public record EditLogDto(Guid Id, Guid? EditedByUserId, string? EditedByUserName, string ChangesJson, DateTime CreatedAt);

public class CreateDebtItemRequest
{
    // Id chứng từ đã có (khi sửa hồ sơ). Để trống = thêm chứng từ mới.
    public Guid? Id { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public string? Notes { get; set; }
    public string? TargetDepartmentCode { get; set; } // "PQLN" hoặc "PDV"
}

public class CreateDebtDocumentRequest
{
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerCif { get; set; }
    public string CustomerType { get; set; } = "company";
    public string WorkflowType { get; set; } = "pkh_pqln_pdv";
    public string IssueDate { get; set; } = string.Empty;
    public string Priority { get; set; } = "normal";
    public string? Notes { get; set; }
    public bool HasDebtDocuments { get; set; }
    public List<CreateDebtItemRequest>? DebtItems { get; set; }
}

public class UpdateDebtDocumentRequest
{
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerCif { get; set; }
    public string CustomerType { get; set; } = "company";
    public string WorkflowType { get; set; } = "pkh_pqln_pdv";
    public string IssueDate { get; set; } = string.Empty;
    public string Priority { get; set; } = "normal";
    public string? Notes { get; set; }
    public bool HasDebtDocuments { get; set; }
    public List<CreateDebtItemRequest>? DebtItems { get; set; }
}

public record ActionWithNotesRequest(string? Notes);
public record VerifySupplementItemsRequest(List<Guid> ItemIds, string? Notes = null);
public record VerifyPqlnSupplementItemsRequest(List<Guid> ItemIds, string? Notes = null);
public record RejectSupplementItemRequest(string Reason);
public record RejectPktReceiveRequest(string Reason);