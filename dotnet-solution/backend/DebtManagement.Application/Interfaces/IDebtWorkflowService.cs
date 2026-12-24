namespace DebtManagement.Application.Interfaces;

public interface IDebtWorkflowService
{
    Task PkhSupApproveAsync(Guid id, string? n, Guid u);
    Task PqlnTakeOwnershipAsync(Guid id, Guid u);
    Task PqlnSubmitSupAsync(Guid id, string? n, Guid u);
    Task PqlnSupApproveAsync(Guid id, string? n, Guid u);
    Task PdvTakeOwnershipAsync(Guid id, Guid u);
    Task PdvPostEntryAsync(Guid id, string? n, Guid u);
    Task PdvSupApproveAsync(Guid id, string? n, Guid u);
    Task ReturnAsync(Guid id, Guid to, string? n, Guid u);
    Task ReturnByCodeAsync(Guid id, string toDepartmentCode, string? n, Guid u);
    Task ResubmitPkhAsync(Guid id, string? n, Guid u);
    Task ReassignReceiverAsync(Guid id, Guid newReceiverId, string targetDepartmentCode, string? reason, Guid u);
    Task PdvTransferToPktAsync(Guid id, string? notes, Guid userId);
    Task PdvStoreAtPdvAsync(Guid id, string? notes, Guid userId);
    Task PktConfirmReceiveAsync(Guid id, string? notes, Guid userId);
    Task PktRejectReceiveAsync(Guid id, string reason, Guid userId);
    Task PktTakeOwnershipAsync(Guid id, Guid userId);
}