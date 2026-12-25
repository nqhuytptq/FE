using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using static DebtManagement.Application.Services.DebtDocumentRules;

namespace DebtManagement.Application.Services;

public class DebtItemVerificationService(
    IDebtDocumentRepository docs,
    IDepartmentRepository departments,
    IUserRepository users,
    IDocumentAuditService audit,
    ISystemSettingService settings) : IDebtItemVerificationService
{
    // Chặng mà người dùng được xác nhận chứng từ: "PQLN", "PDV" (gồm tác nghiệp PGD ở luồng nội bộ), hoặc null.
    private static string? ResolveVerifierStage(AppUser user, Department? dept, DebtDocument d)
        => IsPdvStageStaff(user, dept, d) ? WorkflowConstants.DeptPdv
            : dept?.Code == WorkflowConstants.DeptPqln
              && user.Role == WorkflowConstants.RoleStaff
              && !WorkflowConstants.IsDirectFlow(d.WorkflowType) ? WorkflowConstants.DeptPqln
            : null;

    private async Task TryAutoCompleteDocumentAsync(DebtDocument d, Guid actorUserId, string actorDeptCode, DateTime completedAt)
    {
        var wf = NormalizeWorkflowType(d.WorkflowType);
        var isReadyToAutoComplete =
            d.Status == DocumentStatus.PdvEntryApproved ||
            (wf == WorkflowPkhPqln && d.Status == DocumentStatus.PqlnApproved);

        if (!isReadyToAutoComplete)
            return;

        var pkh = await departments.GetByCodeAsync("PKH");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");

        var latestItems = await docs.GetDebtItemsAsync(d.Id);
        var allCompleted = latestItems.All(x => IsItemCompleted(x, d.WorkflowType, pkh?.Id, pqln?.Id, pdv?.Id));
        if (!allCompleted)
            return;

        var isPdvActor = string.Equals(actorDeptCode, WorkflowConstants.DeptPdv, StringComparison.OrdinalIgnoreCase);

        // Khi bật chuyển PKT (Cài đặt hệ thống): luồng tiêu chuẩn phải qua bước PDV bàn giao bộ hồ sơ sang PKT,
        // kể cả khi chứng từ cuối cùng được xác nhận bởi PQLN (chiều nợ Bán hàng -> PQLN);
        // luồng PKH -> PDV và nội bộ PGD thì bên tiếp nhận chọn lưu tại phòng hoặc chuyển PKT.
        // Khi tắt: hoàn tất ngay như phần bên dưới.
        if (HasPdvFinalStep(wf) && await settings.IsPktTransferEnabledAsync())
        {
            var nextStep = WorkflowConstants.IsDirectFlow(wf)
                ? $"Chờ cán bộ {PdvStageName(d)} chọn nơi lưu hồ sơ"
                : "Chờ cán bộ PDV chuyển toàn bộ hồ sơ sang PKT";

            d.Status = DocumentStatus.PdvPendingTransferPkt;
            // Người chuyển sang PKT phải là cán bộ PDV: nếu người xác nhận cuối không thuộc PDV
            // thì giao cho cán bộ PDV đang xử lý hồ sơ.
            d.PdvFinalVerifierId = isPdvActor ? actorUserId : d.PdvReceiverId;
            d.CompletedAt ??= completedAt;
            await docs.UpdateAsync(d);

            await audit.AddHistoryAsync(
                d.Id,
                d.CurrentDepartmentId,
                d.CurrentDepartmentId,
                CirculationAction.Completed,
                DocumentStatus.PdvPendingTransferPkt,
                actorUserId,
                isPdvActor
                    ? $"Đã xác nhận đủ toàn bộ chứng từ nợ — {nextStep}"
                    : $"Đã xác nhận đủ toàn bộ chứng từ nợ (xác nhận cuối bởi NV {actorDeptCode}) — {nextStep}");
            return;
        }

        d.Status = DocumentStatus.Completed;
        d.CompletedAt = completedAt;
        d.CompletedByUserId = actorUserId;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            d.Id,
            d.CurrentDepartmentId,
            d.CurrentDepartmentId,
            CirculationAction.Completed,
            DocumentStatus.Completed,
            actorUserId,
            $"Tự động hoàn tất hồ sơ: Toàn bộ chứng từ nợ đã được bổ sung và xác nhận đủ (xác nhận cuối bởi NV {(isPdvActor ? PdvStageName(d) : actorDeptCode)})");
    }

    public async Task AddDebtItemsAsync(Guid id, AddDebtItemsRequest r, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");

        var isStaff = user.Role == WorkflowConstants.RoleStaff;
        var canAdd = dept != null && (
            (WorkflowConstants.IsSalesDept(dept.Code)
             && isStaff
             && d.Status is DocumentStatus.PkhPendingSup or DocumentStatus.ReturnedToPkh
             && d.CreatedByUserId == u)
            ||
            (dept.Code == WorkflowConstants.DeptPqln
             && isStaff
             && NormalizeWorkflowType(d.WorkflowType) == WorkflowStandard
             && d.Status is DocumentStatus.PqlnReceived or DocumentStatus.ReturnedToPqln
             && d.PqlnReceiverId == u)
        );

        if (!canAdd || dept == null)
            throw new UnauthorizedAccessException("Bạn không có quyền thêm chứng từ nợ ở trạng thái hiện tại của hồ sơ");

        var items = (r.Items ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x.ItemName))
            .Select(x =>
            {
                if (x.Quantity <= 0)
                    throw new InvalidOperationException($"Số lượng của chứng từ '{x.ItemName.Trim()}' phải lớn hơn hoặc bằng 1.");

                var targetCode = dept.Code == WorkflowConstants.DeptPqln
                    ? WorkflowConstants.DeptPdv
                    : NormalizeSalesTargetDeptCode(d.WorkflowType);
                var targetDeptId = WorkflowConstants.IsPgdInternal(d.WorkflowType) ? dept.Id
                    : targetCode == WorkflowConstants.DeptPdv ? pdv?.Id : pqln?.Id;
                return new DebtItem
                {
                    DebtDocumentId = id,
                    ItemName = x.ItemName.Trim(),
                    Quantity = x.Quantity,
                    Notes = x.Notes,
                    SourceDepartmentId = dept.Id,
                    TargetDepartmentId = targetDeptId,
                    CreatedByUserId = u
                };
            }).ToList();

        if (items.Count == 0) throw new InvalidOperationException("Vui lòng nhập ít nhất một chứng từ");
        if (!await settings.IsMultipleDebtItemsAllowedAsync() && (d.DebtItems.Count(x => x.BorrowedFromItemId == null) + items.Count) > 1)
             throw new InvalidOperationException("Hệ thống đang bật chế độ chỉ cho phép tối đa 1 chứng từ nợ trên mỗi hồ sơ.");
        await docs.AddDebtItemsAsync(items);

        d.HasDebtDocuments = true;
        await docs.UpdateAsync(d);

        var itemsText = string.Join(", ", items.Select(x =>
        {
            var tCode = WorkflowConstants.IsPgdInternal(d.WorkflowType) ? WorkflowConstants.CounterUnitName
                : x.TargetDepartmentId == pdv?.Id ? "PDV" : "PQLN";
            return $"{x.ItemName} (SL: {x.Quantity}) [Nợ {tCode}]";
        }));
        var isGenericNote = string.IsNullOrWhiteSpace(r.Notes)
            || r.Notes.Trim().StartsWith("Thêm chứng từ nợ tại", StringComparison.OrdinalIgnoreCase);

        var note = isGenericNote
            ? $"NV {dept.Code} thêm chứng từ nợ: {itemsText}"
            : $"{r.Notes!.Trim()} ({itemsText})";

        await audit.AddHistoryAsync(id, d.CurrentDepartmentId, d.CurrentDepartmentId, CirculationAction.Supplemented, d.Status, u, note);
    }

    public async Task BorrowDebtItemAsync(Guid documentId, Guid itemId, Guid userId)
    {
        var (user, dept) = await GetActorAsync(users, departments, userId);
        var d = await docs.GetDetailByIdAsync(documentId) ?? throw new InvalidOperationException("Hồ sơ không tồn tại");

        // Vẫn cho mượn sau khi đã chuyển PDV (hồ sơ cũ, hoặc PQLN quên mượn) chừng nào bán hàng còn nợ PQLN.
        // Bản mượn ở giai đoạn này không tự gỡ được: GetEditableItemAsync chỉ cho gỡ khi PQLN đang xử lý.
        var atPqln = d.Status is DocumentStatus.PqlnReceived or DocumentStatus.ReturnedToPqln;
        var afterPqln = d.Status is DocumentStatus.PqlnPendingSup
            or DocumentStatus.PdvPendingReceive
            or DocumentStatus.PdvReceived
            or DocumentStatus.PdvEntryPosted
            or DocumentStatus.PdvEntryApproved;

        if (dept?.Code != WorkflowConstants.DeptPqln
            || user.Role != WorkflowConstants.RoleStaff
            || NormalizeWorkflowType(d.WorkflowType) != WorkflowStandard
            || !(atPqln || afterPqln)
            || d.PqlnReceiverId != userId)
            throw new UnauthorizedAccessException("Chỉ cán bộ PQLN phụ trách hồ sơ luồng tiêu chuẩn mới được ghi nhận nợ PDV theo chứng từ của phòng bán hàng, khi hồ sơ chưa đủ chứng từ");

        var original = d.DebtItems.FirstOrDefault(x => x.Id == itemId)
            ?? throw new InvalidOperationException("Không tìm thấy chứng từ nợ");
        if (d.DebtItems.Any(x => x.BorrowedFromItemId == itemId))
            throw new InvalidOperationException($"Chứng từ '{original.ItemName}' đã có trong danh sách PQLN nợ PDV.");
        if (GetUnborrowedSalesItems(d.DebtItems, d.WorkflowType, dept.Id).All(x => x.Id != itemId))
            throw new InvalidOperationException("Chỉ ghi nhận được theo chứng từ mà phòng bán hàng còn nợ PQLN.");

        var pdv = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv)
            ?? throw new InvalidOperationException("Không tìm thấy phòng PDV.");
        var borrowed = new DebtItem
        {
            DebtDocumentId = documentId,
            SourceDepartmentId = dept.Id,
            TargetDepartmentId = pdv.Id,
            BorrowedFromItemId = original.Id,
            CreatedByUserId = userId
        };
        CopyToBorrowed(original, borrowed);
        await docs.AddDebtItemsAsync([borrowed]);

        await audit.AddHistoryAsync(documentId, d.CurrentDepartmentId, d.CurrentDepartmentId, CirculationAction.Supplemented, d.Status, userId,
            $"NV PQLN ghi nhận nợ PDV theo chứng từ {GetOriginDepartmentCode(d)}: {borrowed.ItemName} (SL: {borrowed.Quantity}){(afterPqln ? " — ghi nhận sau khi PQLN đã hoàn tất xử lý" : "")}");
    }

    private async Task<(DebtDocument Document, DebtItem Item, Department ActorDept)> GetEditableItemAsync(Guid documentId, Guid itemId, Guid userId)
    {
        var (user, dept) = await GetActorAsync(users, departments, userId);
        var document = await docs.GetDetailByIdAsync(documentId)
            ?? throw new InvalidOperationException("Hồ sơ không tồn tại");
        var item = document.DebtItems.FirstOrDefault(x => x.Id == itemId)
            ?? throw new InvalidOperationException("Không tìm thấy chứng từ nợ");

        if (item.IsSupplemented)
            throw new InvalidOperationException("Không thể sửa hoặc xóa chứng từ nợ đã được bổ sung");

        var isStaff = user.Role == WorkflowConstants.RoleStaff;
        var allowed = dept != null && (
            (WorkflowConstants.IsSalesDept(dept.Code)
             && isStaff
             && document.Status is DocumentStatus.PkhPendingSup or DocumentStatus.ReturnedToPkh
             && document.CreatedByUserId == userId
             && (item.SourceDepartmentId == dept.Id || item.SourceDepartmentId == null || WorkflowConstants.IsSalesDept(item.SourceDepartment?.Code)))
            ||
            (dept.Code == WorkflowConstants.DeptPqln
             && isStaff
             && NormalizeWorkflowType(document.WorkflowType) == WorkflowStandard
             && document.Status is DocumentStatus.PqlnReceived or DocumentStatus.ReturnedToPqln
             && document.PqlnReceiverId == userId
             && item.SourceDepartmentId == dept.Id)
        );

        if (!allowed || dept == null)
            throw new UnauthorizedAccessException("Bạn không có quyền sửa/xóa chứng từ nợ ở trạng thái hiện tại của hồ sơ");

        return (document, item, dept);
    }

    public async Task UpdateDebtItemAsync(Guid documentId, Guid itemId, UpdateDebtItemRequest request, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(request.ItemName))
            throw new InvalidOperationException("Tên chứng từ không được để trống");
        if (request.Quantity <= 0)
            throw new InvalidOperationException("Số lượng chứng từ phải lớn hơn hoặc bằng 1");

        var (document, item, dept) = await GetEditableItemAsync(documentId, itemId, userId);
        if (item.BorrowedFromItemId != null)
            throw new InvalidOperationException("Chứng từ này theo chứng từ gốc của phòng bán hàng, không sửa riêng được. Hãy gỡ ra nếu không nợ PDV.");

        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");

        var oldName = item.ItemName;
        var oldQty = item.Quantity;
        item.ItemName = request.ItemName.Trim();
        item.Quantity = request.Quantity;
        item.Notes = request.Notes;

        if (!string.IsNullOrWhiteSpace(request.TargetDepartmentCode))
        {
            var targetCode = dept.Code == WorkflowConstants.DeptPqln
                ? WorkflowConstants.DeptPdv
                : NormalizeSalesTargetDeptCode(document.WorkflowType);
            item.TargetDepartmentId = WorkflowConstants.IsPgdInternal(document.WorkflowType) ? dept.Id
                : targetCode == WorkflowConstants.DeptPdv ? pdv?.Id : pqln?.Id;
        }

        await docs.UpdateDebtItemAsync(item);
        foreach (var borrowed in document.DebtItems.Where(x => x.BorrowedFromItemId == item.Id))
        {
            CopyToBorrowed(item, borrowed);
            await docs.UpdateDebtItemAsync(borrowed);
        }

        await audit.AddHistoryAsync(document.Id, document.CurrentDepartmentId, document.CurrentDepartmentId,
            CirculationAction.Supplemented, document.Status, userId,
            $"Sửa chứng từ nợ: '{oldName}' (SL: {oldQty}) → '{item.ItemName}' (SL: {item.Quantity})");
    }

    public async Task DeleteDebtItemAsync(Guid documentId, Guid itemId, Guid userId)
    {
        var (document, item, dept) = await GetEditableItemAsync(documentId, itemId, userId);
        // Xóa chứng từ gốc thì gỡ luôn bản PQLN đã mượn
        var borrowedIds = document.DebtItems.Where(x => x.BorrowedFromItemId == itemId).Select(x => x.Id).ToList();
        foreach (var borrowedId in borrowedIds)
            await docs.DeleteDebtItemAsync(borrowedId);
        await docs.DeleteDebtItemAsync(itemId);

        if (!document.DebtItems.Any(x => x.Id != itemId && !borrowedIds.Contains(x.Id)))
        {
            document.HasDebtDocuments = false;
            await docs.UpdateAsync(document);
        }

        await audit.AddHistoryAsync(document.Id, document.CurrentDepartmentId, document.CurrentDepartmentId,
            CirculationAction.Supplemented, document.Status, userId, $"{(item.BorrowedFromItemId != null ? $"Gỡ nợ PDV theo chứng từ {GetOriginDepartmentCode(document)}" : "Xóa chứng từ nợ")}: {item.ItemName} (SL: {item.Quantity})");

        await TryAutoCompleteDocumentAsync(document, userId, dept.Code, DateTime.UtcNow);
    }

    public async Task SupplementItemsAsync(Guid id, SupplementItemsRequest r, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại");

        var isStaff = user.Role == WorkflowConstants.RoleStaff;
        var allowed = dept != null && (
            (WorkflowConstants.IsSalesDept(dept.Code) && isStaff && d.CreatedByUserId == u)
            || (dept.Code == WorkflowConstants.DeptPqln && isStaff && NormalizeWorkflowType(d.WorkflowType) == WorkflowStandard && d.PqlnReceiverId == u)
        );
        if (!allowed || dept == null)
            throw new UnauthorizedAccessException("Bạn chỉ được bổ sung chứng từ của hồ sơ do mình phụ trách");

        var requestedIds = (r.SupplementedItemIds ?? []).Distinct().ToList();
        if (requestedIds.Count == 0)
            throw new InvalidOperationException("Vui lòng chọn ít nhất một chứng từ để bổ sung");

        var allItems = await docs.GetDebtItemsAsync(id);
        var targetItems = allItems.Where(x => requestedIds.Contains(x.Id)).ToList();

        bool BelongsToMyDept(DebtItem item) =>
            item.SourceDepartmentId == dept.Id
            || (WorkflowConstants.IsSalesDept(dept.Code) && (item.SourceDepartmentId == null || WorkflowConstants.IsSalesDept(item.SourceDepartment?.Code)));

        if (targetItems.Any(x => !BelongsToMyDept(x)))
            throw new UnauthorizedAccessException($"Nhân viên {dept.Code} không được phép bổ sung chứng từ nợ thuộc phòng ban khác");

        if (dept.Code == WorkflowConstants.DeptPqln)
        {
            var awaiting = GetSalesItemsAwaitingPqln(allItems, d.WorkflowType, dept.Id);
            if (awaiting.Count > 0)
                throw new InvalidOperationException(
                    "PQLN chỉ được trả chứng từ cho PDV sau khi đã xác nhận đủ chứng từ của phòng bán hàng. Còn thiếu: "
                    + string.Join(", ", awaiting.Select(x => $"{x.ItemName} ({(x.IsSupplemented ? "chờ PQLN xác nhận" : "chưa bổ sung")})")));
        }

        var supplementedNames = new List<string>();
        foreach (var x in targetItems)
        {
            if (x.IsSupplemented) continue;
            x.IsSupplemented = true;
            x.SupplementedAt = DateTime.UtcNow;
            x.SupplementedByUserId = u;
            x.LastRejectReason = null;
            x.RejectedAt = null;
            x.RejectedByUserId = null;
            x.RejectedByUserName = null;
            x.RejectedByDepartmentCode = null;
            await docs.UpdateDebtItemAsync(x);
            supplementedNames.Add($"{x.ItemName} (SL: {x.Quantity})");
        }

        if (supplementedNames.Count == 0)
            throw new InvalidOperationException("Vui lòng chọn ít nhất một chứng từ chưa bổ sung");

        var itemsText = string.Join(", ", supplementedNames);
        var note = string.IsNullOrWhiteSpace(r.Notes)
                   || r.Notes.Trim().Equals("Bổ sung chứng từ nợ", StringComparison.OrdinalIgnoreCase)
            ? $"NV {dept.Code} bổ sung chứng từ nợ: {itemsText}"
            : $"{r.Notes.Trim()} ({itemsText})";

        await audit.AddHistoryAsync(id, d.CurrentDepartmentId, d.CurrentDepartmentId, CirculationAction.Supplemented, d.Status, u, note);
    }

    public async Task VerifySupplementItemsAsync(Guid id, VerifySupplementItemsRequest r, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetDetailByIdAsync(id)
            ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");

        var stageCode = ResolveVerifierStage(user, dept, d);
        if (stageCode == null || dept == null)
            throw new UnauthorizedAccessException("Chỉ cán bộ tiếp nhận chứng từ (PQLN, PDV hoặc tác nghiệp của PGD ở hồ sơ nội bộ) mới có quyền xác nhận chứng từ bổ sung.");
        var actorLabel = stageCode == WorkflowConstants.DeptPdv ? PdvStageName(d) : dept.Code;

        if (stageCode == "PQLN" && d.PqlnReceiverId != u)
            throw new UnauthorizedAccessException("Chỉ cán bộ PQLN đang xử lý hồ sơ này mới được xác nhận.");
        if (stageCode == "PDV" && d.PdvReceiverId != u)
            throw new UnauthorizedAccessException($"Chỉ cán bộ {actorLabel} đang xử lý hồ sơ này mới được xác nhận.");

        var pkh = await departments.GetByCodeAsync("PKH");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");
        var docOriginCode = GetOriginDepartmentCode(d);

        var requestedIds = (r.ItemIds ?? []).Distinct().ToList();
        if (requestedIds.Count == 0)
            throw new InvalidOperationException("Vui lòng chọn ít nhất một chứng từ để xác nhận.");

        var targetItems = d.DebtItems.Where(x => requestedIds.Contains(x.Id)).ToList();

        if (targetItems.Any(x => GetTargetDepartmentCode(x, d.WorkflowType, pqln?.Id, pdv?.Id) != stageCode))
            throw new UnauthorizedAccessException($"Chứng từ đã chọn không thuộc danh sách nợ {actorLabel}.");

        if (targetItems.Any(x => !x.IsSupplemented))
            throw new InvalidOperationException("Không thể xác nhận chứng từ khi phòng nợ chưa tích bổ sung.");

        var verifiedNames = new List<string>();
        var sourceDepts = new HashSet<string>();
        var now = DateTime.UtcNow;

        foreach (var x in targetItems)
        {
            if (stageCode == "PDV")
            {
                if (x.IsVerifiedByPdv) continue;
                x.IsVerifiedByPdv = true;
                x.PdvVerifiedAt = now;
                x.PdvVerifiedByUserId = u;
            }
            else
            {
                if (x.IsVerifiedByPqln) continue;
                x.IsVerifiedByPqln = true;
                x.PqlnVerifiedAt = now;
                x.PqlnVerifiedByUserId = u;
            }
            await docs.UpdateDebtItemAsync(x);
            verifiedNames.Add($"{x.ItemName} (SL: {x.Quantity})");
            sourceDepts.Add(GetSourceDepartmentCode(x, pkh?.Id, pqln?.Id, docOriginCode));
        }

        if (verifiedNames.Count == 0)
            throw new InvalidOperationException("Các chứng từ đã chọn đều đã được xác nhận trước đó.");

        var itemsText = string.Join(", ", verifiedNames);
        var fromLabel = string.Join("/", sourceDepts);
        var note = string.IsNullOrWhiteSpace(r.Notes)
            ? $"NV {actorLabel} xác nhận đã nhận chứng từ bổ sung từ {fromLabel}: {itemsText}"
            : $"{r.Notes.Trim()} ({itemsText})";

        await audit.AddHistoryAsync(id, d.CurrentDepartmentId, d.CurrentDepartmentId, CirculationAction.Supplemented, d.Status, u, note);

        await TryAutoCompleteDocumentAsync(d, u, stageCode, now);
    }

    public Task VerifyPqlnSupplementItemsAsync(Guid id, VerifyPqlnSupplementItemsRequest r, Guid u)
        => VerifySupplementItemsAsync(id, new VerifySupplementItemsRequest(r.ItemIds, r.Notes), u);

    public async Task RejectSupplementItemAsync(Guid documentId, Guid itemId, RejectSupplementItemRequest request, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new InvalidOperationException("Vui lòng nhập lý do từ chối chứng từ bổ sung.");

        var (user, dept) = await GetActorAsync(users, departments, userId);
        var d = await docs.GetDetailByIdAsync(documentId)
            ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");

        var stageCode = ResolveVerifierStage(user, dept, d);
        if (stageCode == null || dept == null)
            throw new UnauthorizedAccessException("Chỉ cán bộ chuyên trách đang xử lý hồ sơ mới được quyền từ chối chứng từ bổ sung.");
        var actorLabel = stageCode == WorkflowConstants.DeptPdv ? PdvStageName(d) : dept.Code;

        if (stageCode == "PQLN" && d.PqlnReceiverId != userId)
            throw new UnauthorizedAccessException("Chỉ cán bộ PQLN đang xử lý hồ sơ mới được từ chối.");
        if (stageCode == "PDV" && d.PdvReceiverId != userId)
            throw new UnauthorizedAccessException($"Chỉ cán bộ {actorLabel} đang xử lý hồ sơ mới được từ chối.");

        var item = d.DebtItems.FirstOrDefault(x => x.Id == itemId)
            ?? throw new InvalidOperationException("Không tìm thấy chứng từ nợ.");

        if (!item.IsSupplemented)
            throw new InvalidOperationException("Chứng từ này chưa được đánh dấu bổ sung.");

        var pkh = await departments.GetByCodeAsync("PKH");
        var pqln = await departments.GetByCodeAsync("PQLN");
        var pdv = await departments.GetByCodeAsync("PDV");
        var docOriginCode = GetOriginDepartmentCode(d);

        var targetCode = GetTargetDepartmentCode(item, d.WorkflowType, pqln?.Id, pdv?.Id);
        var alreadyVerified = stageCode == "PDV" ? item.IsVerifiedByPdv : item.IsVerifiedByPqln;

        if (targetCode != stageCode || alreadyVerified)
            throw new UnauthorizedAccessException("Bạn không có quyền từ chối chứng từ này hoặc chứng từ đã được xác nhận.");

        var reason = request.Reason.Trim();
        item.IsSupplemented = false;
        item.SupplementedAt = null;
        item.SupplementedByUserId = null;
        item.LastRejectReason = reason;
        item.RejectedAt = DateTime.UtcNow;
        item.RejectedByUserId = userId;
        item.RejectedByUserName = user.Name;
        item.RejectedByDepartmentCode = dept.Code;

        await docs.UpdateDebtItemAsync(item);

        var sourceCode = GetSourceDepartmentCode(item, pkh?.Id, pqln?.Id, docOriginCode);
        await audit.AddHistoryAsync(
            documentId,
            d.CurrentDepartmentId,
            d.CurrentDepartmentId,
            CirculationAction.Returned,
            d.Status,
            userId,
            $"NV {actorLabel} từ chối chứng từ bổ sung '{item.ItemName}' (SL: {item.Quantity}) ({sourceCode}): {reason}");
    }
}