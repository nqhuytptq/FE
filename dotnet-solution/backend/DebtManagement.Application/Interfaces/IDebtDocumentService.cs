using DebtManagement.Shared.DTOs;

namespace DebtManagement.Application.Interfaces;

public interface IDebtDocumentService
{
    Task VerifySupplementItemsAsync(Guid id, VerifySupplementItemsRequest r, Guid u);
    Task VerifyPqlnSupplementItemsAsync(Guid id, VerifyPqlnSupplementItemsRequest r, Guid u);
    Task<IReadOnlyList<DebtDocumentDto>> GetAllAsync(string? status, Guid? departmentId, string? search, Guid currentUserId);
    Task<DebtDocumentDetailDto?> GetByIdAsync(Guid id, Guid currentUserId);

    Task<DebtDocumentDto> CreateAsync(CreateDebtDocumentRequest request, Guid userId);
    Task<DebtDocumentDto> UpdateAsync(Guid id, UpdateDebtDocumentRequest request, Guid userId);
    Task PkhSupApproveAsync(Guid id, string? notes, Guid supUserId);

    Task PqlnTakeOwnershipAsync(Guid id, Guid staffUserId);
    Task PqlnSubmitSupAsync(Guid id, string? notes, Guid staffUserId);
    Task PqlnSupApproveAsync(Guid id, string? notes, Guid supUserId);

    Task PdvTakeOwnershipAsync(Guid id, Guid staffUserId);
    Task PdvPostEntryAsync(Guid id, string? notes, Guid staffUserId);
    Task PdvSupApproveAsync(Guid id, string? notes, Guid supUserId);

    Task SupplementItemsAsync(Guid id, SupplementItemsRequest request, Guid userId);
    Task AddDebtItemsAsync(Guid id, AddDebtItemsRequest request, Guid userId);
    Task BorrowDebtItemAsync(Guid documentId, Guid itemId, Guid userId);
    Task UpdateDebtItemAsync(Guid documentId, Guid itemId, UpdateDebtItemRequest request, Guid userId);
    Task DeleteDebtItemAsync(Guid documentId, Guid itemId, Guid userId);
    Task ReturnAsync(Guid id, Guid toDepartmentId, string? notes, Guid userId);
    Task ReturnByCodeAsync(Guid id, string toDepartmentCode, string? notes, Guid userId);
    Task ResubmitPkhAsync(Guid id, string? notes, Guid userId);

    Task ReassignReceiverAsync(Guid id, Guid newReceiverId, string targetDepartmentCode, string? reason, Guid u);
    Task RejectSupplementItemAsync(Guid documentId, Guid itemId, RejectSupplementItemRequest request, Guid userId);
    Task DeleteAsync(Guid id, Guid userId);
    Task PdvTransferToPktAsync(Guid id, string? notes, Guid userId);
    Task PdvStoreAtPdvAsync(Guid id, string? notes, Guid userId);
    Task PktConfirmReceiveAsync(Guid id, string? notes, Guid userId);
    Task PktRejectReceiveAsync(Guid id, string reason, Guid userId);
    Task PktTakeOwnershipAsync(Guid id, Guid userId);
}