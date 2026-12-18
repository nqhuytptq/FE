using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using static DebtManagement.Application.Services.DebtDocumentRules;

namespace DebtManagement.Application.Services;

public class DebtDocumentService(
    IDebtDocumentRepository docs,
    IDepartmentRepository departments,
    IUserRepository users,
    IDocumentAuditService audit,
    IDebtWorkflowService workflow,
    IDebtItemVerificationService itemsService,
    ISystemSettingService settings) : IDebtDocumentService
{
    public const string WorkflowStandard = DebtDocumentRules.WorkflowStandard;
    public const string WorkflowDirectPdv = DebtDocumentRules.WorkflowDirectPdv;
    public const string WorkflowPkhPqln = DebtDocumentRules.WorkflowPkhPqln;

        public async Task<IReadOnlyList<DebtDocumentDto>> GetAllAsync(
        string? status, Guid? deptId, string? search, Guid currentUserId)
    {
        var (user, dept) = await GetActorAsync(users, departments, currentUserId);
        var pkh = await departments.GetByCodeAsync("PKH");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");
        var all = await docs.GetAllAsync(status, deptId, search);
        var visible = all.Where(d => CanView(user, dept, d)).ToList();

        return visible.Select(d =>
        {
            var dto = Map(d, pkh?.Id, pqln?.Id, pdv?.Id, user, dept?.Code);
            var originCode = string.IsNullOrWhiteSpace(dto.OriginDepartmentCode)
                ? WorkflowConstants.DeptPkh
                : dto.OriginDepartmentCode;

            List<DebtItemPreviewDto> previews = d.DebtItems is { Count: > 0 }
                ? d.DebtItems
                    .Where(x => CanViewDebtItem(user, dept?.Code, x, d.WorkflowType, pkh?.Id, pqln?.Id, pdv?.Id, originCode))
                    .OrderBy(x => x.CreatedAt)
                    .Select(x =>
                    {
                        var targetCode = GetTargetDepartmentCode(x, d.WorkflowType, pqln?.Id, pdv?.Id);
                        var itemDto = Item(x, null, null, targetCode, null);
                        var isRejected = !itemDto.IsSupplemented && !string.IsNullOrWhiteSpace(itemDto.LastRejectReason);
                        var isVerified = targetCode == "PDV" ? itemDto.IsVerifiedByPdv : itemDto.IsVerifiedByPqln;

                        var (label, tone) = isRejected ? ("Bị từ chối", "rejected")
                            : !itemDto.IsSupplemented ? ("Chưa bổ sung", "danger")
                            : !isVerified ? ($"Chờ {targetCode} XN", "primary")
                            : ("Đã trả", "success");

                        return new DebtItemPreviewDto(itemDto.ItemName, Math.Max(1, itemDto.Quantity), label, tone);
                    })
                    .ToList()
                : [];

            return dto with { DebtItemPreviews = previews };
        }).ToList();
    }


    public async Task<DebtDocumentDetailDto?> GetByIdAsync(Guid id, Guid currentUserId)
    {
        var (user, dept) = await GetActorAsync(users, departments, currentUserId);
        var d = await docs.GetDetailByIdAsync(id);
        if (d == null) return null;
        if (!CanView(user, dept, d))
            throw new UnauthorizedAccessException("Bạn không có quyền xem hồ sơ này");

        var pkh = await departments.GetByCodeAsync("PKH");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");

        var originDept = GetOriginDepartment(d);
        var originCode = GetOriginDepartmentCode(d);
        var originName = originDept?.Name ?? WorkflowConstants.GetDepartmentDisplayName(originCode);

        var visibleItems = new List<DebtItem>();
        var hiddenItemNames = new List<string>();

        foreach (var x in d.DebtItems)
        {
            if (CanViewDebtItem(user, dept?.Code, x, d.WorkflowType, pkh?.Id, pqln?.Id, pdv?.Id, originCode))
            {
                visibleItems.Add(x);
            }
            else if (!string.IsNullOrWhiteSpace(x.ItemName))
            {
                hiddenItemNames.Add(x.ItemName.Trim());
            }
        }

        var allUserIds = visibleItems
            .SelectMany(x => new[] { x.PqlnVerifiedByUserId, x.PdvVerifiedByUserId })
            .Concat(new[]
            {
                d.SupPkhApproverId,
                d.SupPqlnApproverId,
                d.EntryPostedById,
                d.SupPdvEntryApproverId,
                d.CompletedByUserId,
                d.PdvFinalVerifierId,
                d.PktTransferredById,
                d.PktConfirmedById,
                d.PktReceiverId
            })
            .Where(x => x.HasValue && x.Value != Guid.Empty)
            .Select(x => x!.Value)
            .Distinct();

        var userNameCache = new Dictionary<Guid, string?>();
        foreach (var userId in allUserIds)
        {
            var u = await users.GetByIdAsync(userId);
            userNameCache[userId] = u?.Name;
        }

        string? ResolveUserName(Guid? id, string? navName = null)
            => !string.IsNullOrWhiteSpace(navName)
                ? navName
                : (id.HasValue && userNameCache.TryGetValue(id.Value, out var name) ? name : null);

        var mappedItems = visibleItems.Select(x =>
        {
            var targetCode = GetTargetDepartmentCode(x, d.WorkflowType, pqln?.Id, pdv?.Id);
            var targetName = targetCode == "PDV" ? pdv?.Name : pqln?.Name;
            return Item(
                x,
                ResolveUserName(x.PqlnVerifiedByUserId),
                ResolveUserName(x.PdvVerifiedByUserId),
                targetCode,
                targetName);
        }).ToList();

        var distinctHiddenNames = hiddenItemNames
            .OrderByDescending(n => n.Length)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var historyList = (await docs.GetHistoryAsync(id)).Select(h =>
        {
            var maskedNote = MaskHiddenNotes(h.Notes, distinctHiddenNames);
            return Hist(h, maskedNote);
        }).ToList();

        return new(
            d.Id, d.DocumentNumber, d.CustomerName, d.CustomerCif,
            NormalizeCustomerType(d.CustomerType),
            NormalizeWorkflowType(d.WorkflowType),
            d.IssueDate.ToString("yyyy-MM-dd"),
            d.CurrentDepartmentId, d.CurrentDepartment?.Name, d.CurrentDepartment?.Code,
            d.Status.ToString(), d.Priority.ToString().ToLower(),
            d.Notes, d.HasDebtDocuments,
            d.CreatedByUserId, d.CreatedByUser?.Name, d.CreatedAt,
            d.SupPkhApprovedAt, d.SupPkhApproverId, ResolveUserName(d.SupPkhApproverId),
            d.PqlnReceiverId, d.PqlnReceiver?.Name, d.PqlnReceivedAt,
            d.SupPqlnApprovedAt, d.SupPqlnApproverId, ResolveUserName(d.SupPqlnApproverId),
            d.PdvReceiverId, d.PdvReceiver?.Name, d.PdvReceivedAt,
            d.EntryPostedAt, d.EntryPostedById, ResolveUserName(d.EntryPostedById),
            d.SupPdvApprovedEntryAt, d.SupPdvEntryApproverId, ResolveUserName(d.SupPdvEntryApproverId),
            d.CompletedAt, d.CompletedByUserId, ResolveUserName(d.CompletedByUserId),
            d.UpdatedAt,
            mappedItems,
            historyList,
            (await docs.GetEditLogsAsync(id)).Select(Log).ToList(),
            d.ReturnReason, d.ReturnedAt, d.ReturnedByUserId, d.ReturnedByUserName, d.ReturnedFromDepartmentCode,
            hiddenItemNames.Count,
            originCode, originName,
            d.PdvFinalVerifierId, ResolveUserName(d.PdvFinalVerifierId, d.PdvFinalVerifier?.Name),
            d.PktTransferredAt, ResolveUserName(d.PktTransferredById),
            d.PktConfirmedAt, ResolveUserName(d.PktConfirmedById),
            d.PktRejectReason, d.PktRejectedAt, d.PktRejectedByName,
            d.PktReceiverId, ResolveUserName(d.PktReceiverId, d.PktReceiver?.Name), d.PktReceivedAt);
    }

    private static string? MaskHiddenNotes(string? notes, IReadOnlyList<string> hiddenNames)
    {
        if (string.IsNullOrWhiteSpace(notes) || hiddenNames.Count == 0)
            return notes;

        var result = notes;
        foreach (var name in hiddenNames)
        {
            result = result.Replace(name, "[Chứng từ nợ đã ẩn]", StringComparison.OrdinalIgnoreCase);
        }
        return result;
    }

    public async Task<DebtDocumentDto> CreateAsync(CreateDebtDocumentRequest r, Guid uid)
    {
        var (user, salesDept) = await GetActorAsync(users, departments, uid);
        if (salesDept == null || !WorkflowConstants.IsSalesDept(salesDept.Code) || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ nhân viên thuộc khối bán hàng (KHDN, KHBL, PGD LLQ, PGD Cửa Đông) mới được khởi tạo hồ sơ.");

        var pkh = await departments.GetByCodeAsync("PKH");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");
        var nowVn = DateTime.UtcNow.AddHours(7);
        var workflowType = NormalizeWorkflowType(r.WorkflowType);
        var documentNumber = await GenerateUniqueDocumentNumberAsync(nowVn);

        var d = new DebtDocument
        {
            DocumentNumber = documentNumber,
            CustomerName = r.CustomerName.Trim(),
            CustomerCif = string.IsNullOrWhiteSpace(r.CustomerCif) ? null : r.CustomerCif.Trim(),
            CustomerType = NormalizeCustomerType(r.CustomerType),
            WorkflowType = workflowType,
            IssueDate = DateOnly.FromDateTime(nowVn),
            CurrentDepartmentId = salesDept.Id,
            Status = DocumentStatus.PkhPendingSup,
            Priority = Enum.TryParse<DocumentPriority>(r.Priority, true, out var parsedPriority) ? parsedPriority : DocumentPriority.Normal,
            Notes = r.Notes,
            CreatedByUserId = uid
        };

        var debtItems = r.HasDebtDocuments
            ? (r.DebtItems ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x.ItemName))
                .Select(x =>
                {
                    if (x.Quantity <= 0)
                        throw new InvalidOperationException($"Số lượng của chứng từ '{x.ItemName.Trim()}' phải lớn hơn hoặc bằng 1.");

                    var targetCode = NormalizeTargetDeptCode(x.TargetDepartmentCode, workflowType);
                    var targetDeptId = targetCode == "PDV" ? pdv?.Id : pqln?.Id;
                    return new DebtItem
                    {
                        DebtDocumentId = d.Id,
                        ItemName = x.ItemName.Trim(),
                        Quantity = x.Quantity,
                        Notes = x.Notes,
                        SourceDepartmentId = salesDept.Id,
                        TargetDepartmentId = targetDeptId,
                        CreatedByUserId = uid
                    };
                }).ToList()
            : [];
        if (debtItems.Count > 1 && !await settings.IsMultipleDebtItemsAllowedAsync())
        throw new InvalidOperationException("Hệ thống đang bật chế độ chỉ cho phép tối đa 1 chứng từ nợ trên mỗi hồ sơ.");

        d.HasDebtDocuments = debtItems.Count > 0;
        await docs.AddAsync(d);

        if (debtItems.Count > 0)
            await docs.AddDebtItemsAsync(debtItems);

        var flowTag = workflowType switch
        {
            WorkflowDirectPdv => " [Luồng chuyển thẳng PDV]",
            WorkflowPkhPqln => " [Luồng PKH - PQLN]",
            _ => ""
        };
        var itemsSummary = debtItems.Select(x =>
        {
            var tCode = x.TargetDepartmentId == pdv?.Id ? "PDV" : "PQLN";
            return $"{x.ItemName} (SL: {x.Quantity} - Nợ {tCode})";
        });
        var createNote = debtItems.Count > 0
            ? $"Khởi tạo hồ sơ{flowTag} tại {salesDept.Name} ({salesDept.Code}) (Chứng từ nợ: {string.Join(", ", itemsSummary)}) và gửi SUP {salesDept.Code}"
            : $"Khởi tạo hồ sơ{flowTag} tại {salesDept.Name} ({salesDept.Code}) và gửi SUP {salesDept.Code}";

        await audit.AddHistoryAsync(d.Id, null, salesDept.Id, CirculationAction.Created,
            DocumentStatus.PkhPendingSup, uid, createNote);

        return Map((await docs.GetByIdAsync(d.Id))!, pkh?.Id, pqln?.Id, pdv?.Id, user, salesDept.Code);
    }

    private async Task<string> GenerateUniqueDocumentNumberAsync(DateTime nowVn)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var candidate = $"VB-{nowVn:yyyy-MM-dd}-{Random.Shared.Next(100000, 1000000)}";
            var existing = await docs.GetAllAsync(null, null, candidate);
            if (!existing.Any(x => string.Equals(x.DocumentNumber, candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }

        return $"VB-{nowVn:yyyy-MM-dd}-{Random.Shared.Next(10000000, 100000000)}";
    }

    public async Task<DebtDocumentDto> UpdateAsync(Guid id, UpdateDebtDocumentRequest r, Guid uid)
    {
        var (user, dept) = await GetActorAsync(users, departments, uid);
        var pkh = await departments.GetByCodeAsync("PKH");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");
        var d = await docs.GetByIdAsync(id)
            ?? throw new InvalidOperationException("Hồ sơ không tồn tại");

        if (!CanEdit(user, dept, d))
            throw new UnauthorizedAccessException("Bạn chỉ được sửa hồ sơ do chính mình khởi tạo hoặc tiếp nhận");

        d.CustomerName = r.CustomerName.Trim();
        d.CustomerCif = string.IsNullOrWhiteSpace(r.CustomerCif) ? null : r.CustomerCif.Trim();
        d.CustomerType = NormalizeCustomerType(r.CustomerType);
        if (d.Status is DocumentStatus.PkhPendingSup or DocumentStatus.ReturnedToPkh)
            d.WorkflowType = NormalizeWorkflowType(r.WorkflowType);
        d.Priority = Enum.TryParse<DocumentPriority>(r.Priority, true, out var parsedPriority) ? parsedPriority : DocumentPriority.Normal;
        d.Notes = r.Notes;

        if (r.DebtItems != null)
        {
            var isPqlnEditor = string.Equals(dept?.Code, "PQLN", StringComparison.OrdinalIgnoreCase);
            var existingItems = d.DebtItems.ToList();

            // Bảo toàn tuyệt đối các chứng từ đã bổ sung/xác nhận và chứng từ thuộc phòng ban khác
            var lockedItems = existingItems
                .Where(x => x.IsSupplemented || (isPqlnEditor ? x.SourceDepartmentId != pqln?.Id : x.SourceDepartmentId == pqln?.Id))
                .ToList();

            var editableItems = existingItems
                .Where(x => !x.IsSupplemented && (isPqlnEditor ? x.SourceDepartmentId == pqln?.Id : x.SourceDepartmentId != pqln?.Id))
                .ToList();

            if (!r.HasDebtDocuments && lockedItems.Any(x => x.IsSupplemented))
                throw new InvalidOperationException("Không thể xóa danh sách chứng từ nợ vì hồ sơ đã có chứng từ được bổ sung hoặc xác nhận.");

            var incomingItems = r.HasDebtDocuments
                ? r.DebtItems.Where(x => !string.IsNullOrWhiteSpace(x.ItemName)).ToList()
                : [];

            foreach (var item in incomingItems)
            {
                if (item.Quantity <= 0)
                    throw new InvalidOperationException($"Số lượng của chứng từ '{item.ItemName.Trim()}' phải lớn hơn hoặc bằng 1.");
            }

            // Cập nhật tại chỗ các chứng từ chưa bổ sung thuộc phạm vi phòng đang sửa để giữ nguyên Id và CreatedAt
            var matchedCount = Math.Min(editableItems.Count, incomingItems.Count);
            for (int i = 0; i < matchedCount; i++)
            {
                var target = editableItems[i];
                var src = incomingItems[i];
                var targetCode = isPqlnEditor
                    ? "PDV"
                    : NormalizeTargetDeptCode(src.TargetDepartmentCode, d.WorkflowType);

                target.ItemName = src.ItemName.Trim();
                target.Quantity = src.Quantity;
                target.Notes = src.Notes;
                target.TargetDepartmentId = targetCode == "PDV" ? pdv?.Id : pqln?.Id;
            }

            // Xóa các chứng từ chưa bổ sung bị loại bỏ khỏi danh sách (không đụng vào lockedItems)
            for (int i = matchedCount; i < editableItems.Count; i++)
            {
                d.DebtItems.Remove(editableItems[i]);
            }

            // Thêm mới các dòng phát sinh thêm
            var addedItems = new List<DebtItem>();
            for (int i = matchedCount; i < incomingItems.Count; i++)
            {
                var src = incomingItems[i];
                var targetCode = isPqlnEditor
                    ? "PDV"
                    : NormalizeTargetDeptCode(src.TargetDepartmentCode, d.WorkflowType);

                addedItems.Add(new DebtItem
                {
                    DebtDocumentId = id,
                    ItemName = src.ItemName.Trim(),
                    Quantity = src.Quantity,
                    Notes = src.Notes,
                    SourceDepartmentId = dept?.Id,
                    TargetDepartmentId = targetCode == "PDV" ? pdv?.Id : pqln?.Id,
                    CreatedByUserId = uid
                });
            }
            if ((lockedItems.Count + matchedCount + addedItems.Count) > 1
                && !await settings.IsMultipleDebtItemsAllowedAsync())
            {
                throw new InvalidOperationException("Hệ thống đang bật chế độ chỉ cho phép tối đa 1 chứng từ nợ trên mỗi hồ sơ.");
            }

            if (addedItems.Count > 0)
                await docs.AddDebtItemsAsync(addedItems);

            d.HasDebtDocuments = (lockedItems.Count + matchedCount + addedItems.Count) > 0;
        }
        else
        {
            d.HasDebtDocuments = d.DebtItems.Count > 0 || r.HasDebtDocuments;
        }

        await docs.UpdateAsync(d);
        return Map((await docs.GetByIdAsync(id))!, pkh?.Id, pqln?.Id, pdv?.Id, user, dept?.Code);
    }

    public Task DeleteAsync(Guid id) => docs.DeleteAsync(id);

    public Task PkhSupApproveAsync(Guid id, string? n, Guid u) => workflow.PkhSupApproveAsync(id, n, u);
    public Task PqlnTakeOwnershipAsync(Guid id, Guid u) => workflow.PqlnTakeOwnershipAsync(id, u);
    public Task PqlnSubmitSupAsync(Guid id, string? n, Guid u) => workflow.PqlnSubmitSupAsync(id, n, u);
    public Task PqlnSupApproveAsync(Guid id, string? n, Guid u) => workflow.PqlnSupApproveAsync(id, n, u);
    public Task PdvTakeOwnershipAsync(Guid id, Guid u) => workflow.PdvTakeOwnershipAsync(id, u);
    public Task PdvPostEntryAsync(Guid id, string? n, Guid u) => workflow.PdvPostEntryAsync(id, n, u);
    public Task PdvSupApproveAsync(Guid id, string? n, Guid u) => workflow.PdvSupApproveAsync(id, n, u);
    public Task ReturnAsync(Guid id, Guid to, string? n, Guid u) => workflow.ReturnAsync(id, to, n, u);

    public Task AddDebtItemsAsync(Guid id, AddDebtItemsRequest r, Guid u) => itemsService.AddDebtItemsAsync(id, r, u);
    public Task UpdateDebtItemAsync(Guid documentId, Guid itemId, UpdateDebtItemRequest request, Guid userId) => itemsService.UpdateDebtItemAsync(documentId, itemId, request, userId);
    public Task DeleteDebtItemAsync(Guid documentId, Guid itemId, Guid userId) => itemsService.DeleteDebtItemAsync(documentId, itemId, userId);
    public Task SupplementItemsAsync(Guid id, SupplementItemsRequest r, Guid u) => itemsService.SupplementItemsAsync(id, r, u);
    public Task VerifySupplementItemsAsync(Guid id, VerifySupplementItemsRequest r, Guid u) => itemsService.VerifySupplementItemsAsync(id, r, u);
    public Task VerifyPqlnSupplementItemsAsync(Guid id, VerifyPqlnSupplementItemsRequest r, Guid u) => itemsService.VerifyPqlnSupplementItemsAsync(id, r, u);
    public Task ReturnByCodeAsync(Guid id, string toDepartmentCode, string? n, Guid u) => workflow.ReturnByCodeAsync(id, toDepartmentCode, n, u);
    public Task ResubmitPkhAsync(Guid id, string? n, Guid u) => workflow.ResubmitPkhAsync(id, n, u);
    public Task RejectSupplementItemAsync(Guid documentId, Guid itemId, RejectSupplementItemRequest request, Guid userId) => itemsService.RejectSupplementItemAsync(documentId, itemId, request, userId);
    public Task ReassignReceiverAsync(Guid id, Guid newReceiverId, string targetDepartmentCode, string? reason, Guid u)
        => workflow.ReassignReceiverAsync(id, newReceiverId, targetDepartmentCode, reason, u);
    public Task PdvTransferToPktAsync(Guid id, string? n, Guid u) => workflow.PdvTransferToPktAsync(id, n, u);
    public Task PktTakeOwnershipAsync(Guid id, Guid u) => workflow.PktTakeOwnershipAsync(id, u);
    public Task PktConfirmReceiveAsync(Guid id, string? n, Guid u) => workflow.PktConfirmReceiveAsync(id, n, u);
    public Task PktRejectReceiveAsync(Guid id, string reason, Guid u) => workflow.PktRejectReceiveAsync(id, reason, u);
}