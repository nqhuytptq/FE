using DebtManagement.Shared.Constants;
using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using static DebtManagement.Application.Services.DebtDocumentRules;

namespace DebtManagement.Application.Services;

public class DebtWorkflowService(
    IDebtDocumentRepository docs,
    IDepartmentRepository departments,
    IUserRepository users,
    IDocumentAuditService audit,
    ISystemSettingService settings) : IDebtWorkflowService
{
    // Bên tiếp nhận ở chặng PDV: nhân viên PDV, hoặc cán bộ tác nghiệp của đúng PGD ở luồng nội bộ.
    private static Department RequirePdvStageStaff(AppUser user, Department? dept, DebtDocument d, string action)
    {
        if (IsPdvStageStaff(user, dept, d)) return dept!;
        throw new UnauthorizedAccessException(WorkflowConstants.IsPgdInternal(d.WorkflowType)
            ? $"Chỉ cán bộ {PdvStageName(d)} mới được {action}."
            : $"Chỉ nhân viên phòng PDV mới được {action}.");
    }

    public async Task PkhSupApproveAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        var originCode = GetOriginDepartmentCode(d);

        if (dept == null || !WorkflowConstants.IsSalesDept(dept.Code)
            || !string.Equals(dept.Code, originCode, StringComparison.OrdinalIgnoreCase)
            || user.Role != WorkflowConstants.RoleManager)
        {
            throw new UnauthorizedAccessException($"Chỉ Lãnh đạo {originCode} (SUP {originCode}) mới được duyệt hồ sơ này.");
        }

        if (d.Status != DocumentStatus.PkhPendingSup)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái chờ SUP duyệt.");

        var wf = NormalizeWorkflowType(d.WorkflowType);
        var now = DateTime.UtcNow;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        d.SupPkhApprovedAt = now;
        d.SupPkhApproverId = u;

        if (wf == WorkflowPgdInternal)
        {
            d.Status = DocumentStatus.PdvPendingReceive;
            d.CurrentDepartmentId = dept.Id;
            await docs.UpdateAsync(d);

            await audit.AddHistoryAsync(
                id, dept.Id, dept.Id,
                CirculationAction.PkhSupApproved, DocumentStatus.PdvPendingReceive, u,
                $"SUP {originCode} duyệt và chuyển hồ sơ cho bộ phận Tác nghiệp{extraNote}");
        }
        else if (wf == WorkflowDirectPdv)
        {
            var pdv = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv)
                ?? throw new InvalidOperationException("Không tìm thấy phòng PDV.");
            d.Status = DocumentStatus.PdvPendingReceive;
            d.CurrentDepartmentId = pdv.Id;
            await docs.UpdateAsync(d);

            await audit.AddHistoryAsync(
                id, dept.Id, pdv.Id,
                CirculationAction.PkhSupApproved, DocumentStatus.PdvPendingReceive, u,
                $"SUP {originCode} duyệt và chuyển thẳng hồ sơ sang PDV{extraNote}");
        }
        else
        {
            var pqln = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln)
                ?? throw new InvalidOperationException("Không tìm thấy phòng PQLN.");
            EnforceStandardSalesTarget(d, pqln.Id);
            d.Status = DocumentStatus.PqlnPendingReceive;
            d.CurrentDepartmentId = pqln.Id;
            await docs.UpdateAsync(d);

            await audit.AddHistoryAsync(
                id, dept.Id, pqln.Id,
                CirculationAction.PkhSupApproved, DocumentStatus.PqlnPendingReceive, u,
                $"SUP {originCode} duyệt và chuyển hồ sơ sang PQLN{extraNote}");
        }
    }

    public async Task PqlnTakeOwnershipAsync(Guid id, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPqln || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ nhân viên phòng PQLN mới được tiếp nhận hồ sơ.");

        var d = await docs.GetByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (WorkflowConstants.IsDirectFlow(d.WorkflowType))
            throw new InvalidOperationException("Hồ sơ luồng này không đi qua PQLN.");
        if (d.Status != DocumentStatus.PqlnPendingReceive)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái chờ PQLN tiếp nhận.");

        // Cập nhật có điều kiện (atomic) để tránh 2 cán bộ cùng tiếp nhận một hồ sơ
        if (!await docs.TryTakePqlnOwnershipAsync(id, u, DateTime.UtcNow))
            throw new InvalidOperationException("Hồ sơ đã được cán bộ PQLN khác tiếp nhận. Vui lòng tải lại danh sách.");

        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.PqlnReceived, DocumentStatus.PqlnReceived, u,
            $"NV PQLN ({user.Name}) tiếp nhận xử lý hồ sơ");
    }

    public async Task PqlnSubmitSupAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPqln || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ nhân viên phòng PQLN mới được hoàn tất xử lý PQLN.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        var wf = NormalizeWorkflowType(d.WorkflowType);
        if (WorkflowConstants.IsDirectFlow(wf))
            throw new InvalidOperationException("Hồ sơ luồng này không đi qua PQLN.");
        if (d.Status is not (DocumentStatus.PqlnReceived or DocumentStatus.ReturnedToPqln))
            throw new InvalidOperationException("Hồ sơ không ở trạng thái PQLN đang xử lý.");
        if (d.PqlnReceiverId != u)
            throw new UnauthorizedAccessException("Chỉ cán bộ PQLN đang xử lý hồ sơ này mới được thực hiện.");

        var pkh = await departments.GetByCodeAsync(WorkflowConstants.DeptPkh);
        var pqln = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdv = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var now = DateTime.UtcNow;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        if (wf == WorkflowPkhPqln)
        {
            d.PqlnApprovedAt ??= now;
            var allItemsCompleted = d.DebtItems.All(x => IsItemCompleted(x, d.WorkflowType, pkh?.Id, pqln?.Id, pdv?.Id));
            if (allItemsCompleted)
            {
                d.Status = DocumentStatus.Completed;
                d.CompletedAt = now;
                d.CompletedByUserId = u;
                await docs.UpdateAsync(d);

                await audit.AddHistoryAsync(
                    id, dept.Id, dept.Id,
                    CirculationAction.Completed, DocumentStatus.Completed, u,
                    $"NV PQLN hoàn tất xử lý — Toàn bộ chứng từ nợ đã đủ, hồ sơ Hoàn tất{extraNote}");
            }
            else
            {
                d.Status = DocumentStatus.PqlnApproved;
                await docs.UpdateAsync(d);

                await audit.AddHistoryAsync(
                    id, dept.Id, dept.Id,
                    CirculationAction.PqlnSubmittedSup, DocumentStatus.PqlnApproved, u,
                    $"NV PQLN hoàn tất xử lý (Đang chờ bổ sung & xác nhận đủ chứng từ nợ){extraNote}");
            }
            return;
        }

        if (pdv == null)
            throw new InvalidOperationException("Không tìm thấy phòng PDV.");

        // Ghi lại chứng từ bán hàng còn nợ mà PQLN không mượn, để đối chiếu khi tính SLA chặng PQLN -> PDV.
        var unborrowed = GetUnborrowedSalesItems(d.DebtItems, d.WorkflowType, dept.Id);
        var unborrowedNote = unborrowed.Count == 0
            ? ""
            : $" — PQLN xác nhận không nợ PDV: {string.Join(", ", unborrowed.Select(x => x.ItemName))}";

        d.Status = DocumentStatus.PdvPendingReceive;
        d.CurrentDepartmentId = pdv.Id;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, pdv.Id,
            CirculationAction.PqlnSubmittedSup, DocumentStatus.PdvPendingReceive, u,
            $"NV PQLN hoàn tất xử lý và chuyển hồ sơ sang PDV{unborrowedNote}{extraNote}");
    }

    public async Task PqlnSupApproveAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPqln || user.Role != WorkflowConstants.RoleManager)
            throw new UnauthorizedAccessException("Chỉ Lãnh đạo PQLN mới được duyệt hồ sơ tồn đọng ở bước này.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (d.Status != DocumentStatus.PqlnPendingSup)
            throw new InvalidOperationException("Quy trình mới không còn bước SUP PQLN duyệt.");

        var pkh = await departments.GetByCodeAsync(WorkflowConstants.DeptPkh);
        var pqln = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdv = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var wf = NormalizeWorkflowType(d.WorkflowType);
        var now = DateTime.UtcNow;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        d.SupPqlnApprovedAt = now;
        d.SupPqlnApproverId = u;

        if (wf == WorkflowPkhPqln)
        {
            var allDone = d.DebtItems.All(x => IsItemCompleted(x, d.WorkflowType, pkh?.Id, pqln?.Id, pdv?.Id));
            d.Status = allDone ? DocumentStatus.Completed : DocumentStatus.PqlnApproved;
            if (allDone)
            {
                d.CompletedAt = now;
                d.CompletedByUserId = u;
            }
            await docs.UpdateAsync(d);
            await audit.AddHistoryAsync(id, dept.Id, dept.Id, CirculationAction.PqlnSupApproved, d.Status, u, $"SUP PQLN duyệt hồ sơ{extraNote}");
            return;
        }

        d.Status = DocumentStatus.PdvPendingReceive;
        d.CurrentDepartmentId = pdv!.Id;
        await docs.UpdateAsync(d);
        await audit.AddHistoryAsync(id, dept.Id, pdv.Id, CirculationAction.PqlnSupApproved, DocumentStatus.PdvPendingReceive, u, $"SUP PQLN duyệt và chuyển hồ sơ sang PDV{extraNote}");
    }

    public async Task PdvTakeOwnershipAsync(Guid id, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        dept = RequirePdvStageStaff(user, dept, d, "tiếp nhận hồ sơ");
        if (NormalizeWorkflowType(d.WorkflowType) == WorkflowPkhPqln)
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không đi qua PDV.");
        if (d.Status != DocumentStatus.PdvPendingReceive)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái chờ tiếp nhận.");

        // Cập nhật có điều kiện (atomic) để tránh 2 cán bộ cùng tiếp nhận một hồ sơ
        if (!await docs.TryTakePdvOwnershipAsync(id, u, DateTime.UtcNow))
            throw new InvalidOperationException($"Hồ sơ đã được cán bộ {PdvStageName(d)} khác tiếp nhận. Vui lòng tải lại danh sách.");

        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.PdvReceived, DocumentStatus.PdvReceived, u,
            $"NV {PdvStageName(d)} ({user.Name}) tiếp nhận xử lý hồ sơ");
    }

    public async Task PdvPostEntryAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        dept = RequirePdvStageStaff(user, dept, d, "xác nhận đi bút toán");
        if (NormalizeWorkflowType(d.WorkflowType) == WorkflowConstants.WorkflowPkhPqln)
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không đi qua PDV.");
        if (d.Status != DocumentStatus.PdvReceived)
            throw new InvalidOperationException($"Hồ sơ không ở trạng thái {PdvStageName(d)} đang xử lý.");
        if (d.PdvReceiverId != u)
            throw new UnauthorizedAccessException($"Chỉ cán bộ {PdvStageName(d)} đang xử lý hồ sơ này mới được thực hiện.");

        var pkh = await departments.GetByCodeAsync(WorkflowConstants.DeptPkh);
        var pqln = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdv = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var now = DateTime.UtcNow;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        d.EntryPostedAt = now;
        d.EntryPostedById = u;

        var allItemsCompleted = d.DebtItems.All(x => IsItemCompleted(x, d.WorkflowType, pkh?.Id, pqln?.Id, pdv?.Id));
        if (allItemsCompleted)
        {
            if (HasPdvFinalStep(d.WorkflowType) && await settings.IsPktTransferEnabledAsync())
            {
                var nextStep = WorkflowConstants.IsDirectFlow(d.WorkflowType)
                    ? $"Chờ cán bộ {PdvStageName(d)} chọn nơi lưu hồ sơ"
                    : "Chờ chuyển toàn bộ hồ sơ sang PKT";
                d.Status = DocumentStatus.PdvPendingTransferPkt;
                d.PdvFinalVerifierId = u;
                d.CompletedAt ??= now;
                await docs.UpdateAsync(d);

                await audit.AddHistoryAsync(
                    id, dept.Id, dept.Id,
                    CirculationAction.PdvEntryPosted, DocumentStatus.PdvPendingTransferPkt, u,
                    $"NV {PdvStageName(d)} xác nhận đi bút toán (chứng từ đã đủ) — {nextStep}{extraNote}");
            }
            else
            {
                d.Status = DocumentStatus.Completed;
                d.CompletedAt = now;
                d.CompletedByUserId = u;
                await docs.UpdateAsync(d);

                await audit.AddHistoryAsync(
                    id, dept.Id, dept.Id,
                    CirculationAction.Completed, DocumentStatus.Completed, u,
                    $"NV {PdvStageName(d)} xác nhận đi bút toán — Toàn bộ chứng từ nợ đã đủ, hồ sơ Hoàn tất{extraNote}");
            }
        }
        else
        {
            d.Status = DocumentStatus.PdvEntryApproved;
            await docs.UpdateAsync(d);

            await audit.AddHistoryAsync(
                id, dept.Id, dept.Id,
                CirculationAction.PdvEntryPosted, DocumentStatus.PdvEntryApproved, u,
                $"NV {PdvStageName(d)} xác nhận đi bút toán (Đang chờ bổ sung & xác nhận đủ chứng từ nợ){extraNote}");
        }
    }

    public async Task PdvSupApproveAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPdv || user.Role != WorkflowConstants.RoleManager)
            throw new UnauthorizedAccessException("Chỉ Lãnh đạo PDV mới được duyệt hồ sơ tồn đọng ở bước này.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (d.Status != DocumentStatus.PdvEntryPosted)
            throw new InvalidOperationException("Quy trình mới không còn bước SUP PDV duyệt bút toán.");

        var pkh = await departments.GetByCodeAsync(WorkflowConstants.DeptPkh);
        var pqln = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdv = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var now = DateTime.UtcNow;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        d.SupPdvApprovedEntryAt = now;
        d.SupPdvEntryApproverId = u;

        var allDone = d.DebtItems.All(x => IsItemCompleted(x, d.WorkflowType, pkh?.Id, pqln?.Id, pdv?.Id));
        var waitsForStorageChoice = NormalizeWorkflowType(d.WorkflowType) == WorkflowDirectPdv
            && await settings.IsPktTransferEnabledAsync();
        d.Status = !allDone ? DocumentStatus.PdvEntryApproved
            : waitsForStorageChoice ? DocumentStatus.PdvPendingTransferPkt
            : DocumentStatus.Completed;
        if (allDone && waitsForStorageChoice)
        {
            d.PdvFinalVerifierId = d.PdvReceiverId;
            d.CompletedAt ??= now;
        }
        else if (allDone)
        {
            d.CompletedAt = now;
            d.CompletedByUserId = u;
        }
        await docs.UpdateAsync(d);
        await audit.AddHistoryAsync(id, dept.Id, dept.Id, CirculationAction.PdvSupApprovedEntry, d.Status, u, $"SUP PDV duyệt bút toán{extraNote}");
    }

    public async Task ResubmitPkhAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        var originCode = GetOriginDepartmentCode(d);

        if (dept == null || !WorkflowConstants.IsSalesDept(dept.Code) || user.Role != WorkflowConstants.RoleStaff || d.CreatedByUserId != u)
            throw new UnauthorizedAccessException("Chỉ người khởi tạo hồ sơ mới được gửi lại.");
        if (WorkflowConstants.IsPgdInternal(d.WorkflowType) && !string.Equals(dept.Code, originCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException($"Hồ sơ nội bộ thuộc {originCode}, chỉ cán bộ đang ở {originCode} mới được gửi lại.");
        if (d.Status != DocumentStatus.ReturnedToPkh)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái bị trả về phòng khởi tạo.");

        d.Status = DocumentStatus.PkhPendingSup;
        d.CurrentDepartmentId = dept.Id;
        d.ReturnReason = null;
        await docs.UpdateAsync(d);

        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $": {n.Trim()}";
        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.Created, DocumentStatus.PkhPendingSup, u,
            $"NV {originCode} chỉnh sửa và gửi lại SUP {originCode}{extraNote}");
    }

    public async Task ReturnAsync(Guid id, Guid to, string? n, Guid u)
    {
        var targetDept = await departments.GetByIdAsync(to)
            ?? throw new InvalidOperationException("Phòng ban nhận trả về không tồn tại.");
        await ReturnByCodeAsync(id, targetDept.Code, n, u);
    }

    public async Task ReturnByCodeAsync(Guid id, string toDepartmentCode, string? n, Guid u)
    {
        if (string.IsNullOrWhiteSpace(n))
            throw new InvalidOperationException("Vui lòng nhập lý do trả lại hồ sơ.");

        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept == null)
            throw new UnauthorizedAccessException("Tài khoản chưa được gán phòng ban.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        var wf = NormalizeWorkflowType(d.WorkflowType);
        var originCode = GetOriginDepartmentCode(d);
        var targetCode = toDepartmentCode.Trim().ToUpperInvariant();
        var targetDept = await departments.GetByCodeAsync(targetCode)
            ?? throw new InvalidOperationException($"Không tìm thấy phòng ban đích ({targetCode}).");

        var isStaff = user.Role == WorkflowConstants.RoleStaff;
        var isManager = user.Role == WorkflowConstants.RoleManager;
        var actorCode = dept.Code.Trim().ToUpperInvariant();

        bool allowed = false;
        DocumentStatus nextStatus = DocumentStatus.ReturnedToPkh;

        if (WorkflowConstants.IsSalesDept(actorCode)
            && string.Equals(actorCode, originCode, StringComparison.OrdinalIgnoreCase)
            && isManager
            && d.Status == DocumentStatus.PkhPendingSup
            && string.Equals(targetCode, originCode, StringComparison.OrdinalIgnoreCase))
        {
            allowed = true;
            nextStatus = DocumentStatus.ReturnedToPkh;
        }
        else if (wf == WorkflowPgdInternal
                 && IsPdvStageStaff(user, dept, d)
                 && (d.Status == DocumentStatus.PdvPendingReceive
                     || (d.Status == DocumentStatus.PdvReceived && d.PdvReceiverId == u))
                 && string.Equals(targetCode, originCode, StringComparison.OrdinalIgnoreCase))
        {
            allowed = true;
            nextStatus = DocumentStatus.ReturnedToPkh;
            d.PdvReceiverId = null;
            d.PdvReceivedAt = null;
        }
        else if (actorCode == WorkflowConstants.DeptPqln
                 && !WorkflowConstants.IsDirectFlow(wf)
                 && isStaff
                 && (d.Status == DocumentStatus.PqlnPendingReceive
                     || (d.Status is DocumentStatus.PqlnReceived or DocumentStatus.ReturnedToPqln && d.PqlnReceiverId == u))
                 && string.Equals(targetCode, originCode, StringComparison.OrdinalIgnoreCase))
        {
            allowed = true;
            nextStatus = DocumentStatus.ReturnedToPkh;
            d.PqlnReceiverId = null;
            d.PqlnReceivedAt = null;
        }
        else if (actorCode == WorkflowConstants.DeptPdv
                 && wf is WorkflowStandard or WorkflowDirectPdv
                 && isStaff
                 && (d.Status == DocumentStatus.PdvPendingReceive
                     || (d.Status == DocumentStatus.PdvReceived && d.PdvReceiverId == u)))
        {
            if (targetCode == WorkflowConstants.DeptPqln && wf == WorkflowStandard)
            {
                allowed = true;
                nextStatus = DocumentStatus.ReturnedToPqln;
                d.PdvReceiverId = null;
                d.PdvReceivedAt = null;
            }
            else if (string.Equals(targetCode, originCode, StringComparison.OrdinalIgnoreCase))
            {
                allowed = true;
                nextStatus = DocumentStatus.ReturnedToPkh;
                d.PdvReceiverId = null;
                d.PdvReceivedAt = null;
                d.PqlnReceiverId = null;
                d.PqlnReceivedAt = null;
            }
        }

        if (!allowed)
            throw new UnauthorizedAccessException("Bạn không có quyền trả lại hồ sơ ở bước hiện tại.");

        var reason = n.Trim();
        d.Status = nextStatus;
        d.CurrentDepartmentId = targetDept.Id;
        d.ReturnReason = reason;
        d.ReturnedAt = DateTime.UtcNow;
        d.ReturnedByUserId = u;
        d.ReturnedByUserName = user.Name;
        d.ReturnedFromDepartmentCode = actorCode;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, targetDept.Id,
            CirculationAction.Returned, nextStatus, u,
            wf == WorkflowPgdInternal && !isManager
                ? $"Trả lại hồ sơ từ {PdvStageName(d)} về người tạo: {reason}"
                : $"Trả lại hồ sơ từ {actorCode} về {targetCode}: {reason}");
    }

    public async Task ReassignReceiverAsync(Guid id, Guid newReceiverId, string targetDepartmentCode, string? reason, Guid u)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("Vui lòng nhập lý do điều chuyển cán bộ tiếp nhận.");

        var (actor, actorDept) = await GetActorAsync(users, departments, u);
        var targetCode = targetDepartmentCode.Trim().ToUpperInvariant();
        if (targetCode is not (WorkflowConstants.DeptPqln or WorkflowConstants.DeptPdv or WorkflowConstants.DeptPkt))
            throw new InvalidOperationException("Chỉ hỗ trợ đổi cán bộ tiếp nhận tại PQLN, PDV hoặc PKT.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        var wf = NormalizeWorkflowType(d.WorkflowType);
        // Luồng nội bộ PGD: chặng "PDV" do bộ phận tác nghiệp của PGD đảm nhận.
        var isCounterStage = targetCode == WorkflowConstants.DeptPdv && wf == WorkflowPgdInternal;
        var stageDeptCode = isCounterStage ? GetOriginDepartmentCode(d) : targetCode;
        var stageLabel = isCounterStage ? PdvStageName(d) : targetCode;

        var isAllowedActor = actor.Role == WorkflowConstants.RoleAdmin
            || (actor.Role == WorkflowConstants.RoleManager
                && string.Equals(actorDept?.Code, stageDeptCode, StringComparison.OrdinalIgnoreCase));
        if (!isAllowedActor)
            throw new UnauthorizedAccessException($"Chỉ Quản trị viên hoặc Lãnh đạo {stageDeptCode} mới được đổi người tiếp nhận.");

        if (targetCode == WorkflowConstants.DeptPqln && WorkflowConstants.IsDirectFlow(wf))
            throw new InvalidOperationException("Hồ sơ luồng này không có cán bộ PQLN.");
        if (targetCode == WorkflowConstants.DeptPdv && wf == WorkflowPkhPqln)
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không có cán bộ PDV.");
        if (targetCode == WorkflowConstants.DeptPkt && wf == WorkflowPkhPqln)
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không có cán bộ PKT.");

        var newReceiver = await users.GetByIdAsync(newReceiverId)
            ?? throw new InvalidOperationException("Không tìm thấy nhân viên được chọn.");
        var newReceiverDept = newReceiver.DepartmentId.HasValue
            ? await departments.GetByIdAsync(newReceiver.DepartmentId.Value)
            : null;

        if (!newReceiver.IsActive
            || newReceiver.Role != (isCounterStage ? WorkflowConstants.RolePgdCounter : WorkflowConstants.RoleStaff)
            || !string.Equals(newReceiverDept?.Code, stageDeptCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(isCounterStage
                ? $"Người thay thế phải là cán bộ tác nghiệp đang hoạt động của {stageDeptCode}."
                : $"Cán bộ thay thế phải là nhân viên (staff) đang hoạt động thuộc phòng {targetCode}.");
        }

        string oldReceiverName;
        if (targetCode == WorkflowConstants.DeptPqln)
        {
            var currentReceiverId = d.PqlnReceiverId
                ?? throw new InvalidOperationException("Hồ sơ chưa có cán bộ PQLN tiếp nhận để thay đổi.");
            if (currentReceiverId == newReceiver.Id)
                throw new InvalidOperationException("Cán bộ được chọn đang là người tiếp nhận hồ sơ này.");

            oldReceiverName = d.PqlnReceiver?.Name
                ?? (await users.GetByIdAsync(currentReceiverId))?.Name
                ?? "Chưa rõ";

            d.PqlnReceiverId = newReceiver.Id;
            d.PqlnReceiver = newReceiver;
        }
        else if (targetCode == WorkflowConstants.DeptPdv)
        {
            var currentReceiverId = d.PdvReceiverId
                ?? throw new InvalidOperationException($"Hồ sơ chưa có cán bộ {stageLabel} tiếp nhận để thay đổi.");
            if (currentReceiverId == newReceiver.Id)
                throw new InvalidOperationException("Cán bộ được chọn đang là người tiếp nhận hồ sơ này.");

            oldReceiverName = d.PdvReceiver?.Name
                ?? (await users.GetByIdAsync(currentReceiverId))?.Name
                ?? "Chưa rõ";

            d.PdvReceiverId = newReceiver.Id;
            d.PdvReceiver = newReceiver;
            if (d.Status is DocumentStatus.PdvPendingTransferPkt or DocumentStatus.PktRejected)
            {
                d.PdvFinalVerifierId = newReceiver.Id;
                d.PdvFinalVerifier = newReceiver;
            }
        }
        else
        {
            if (d.Status != DocumentStatus.PktReceived)
                throw new InvalidOperationException("Chỉ có thể đổi cán bộ PKT khi hồ sơ đang ở bước PKT kiểm tra.");

            var currentReceiverId = d.PktReceiverId
                ?? throw new InvalidOperationException("Hồ sơ chưa có cán bộ PKT tiếp nhận để thay đổi.");
            if (currentReceiverId == newReceiver.Id)
                throw new InvalidOperationException("Cán bộ được chọn đang là người tiếp nhận hồ sơ này.");

            oldReceiverName = d.PktReceiver?.Name
                ?? (await users.GetByIdAsync(currentReceiverId))?.Name
                ?? "Chưa rõ";

            d.PktReceiverId = newReceiver.Id;
            d.PktReceiver = newReceiver;
        }

        await docs.UpdateAsync(d);

        var targetDept = await departments.GetByCodeAsync(stageDeptCode);
        var deptIdForAudit = targetDept?.Id ?? d.CurrentDepartmentId;
        await audit.AddHistoryAsync(
            id, deptIdForAudit, deptIdForAudit,
            CirculationAction.ReceiverReassigned, d.Status, u,
            $"Đổi cán bộ tiếp nhận ({stageLabel}): {oldReceiverName} → {newReceiver.Name}. Lý do: {reason.Trim()}");
    }

    public async Task PdvTransferToPktAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        dept = RequirePdvStageStaff(user, dept, d, "chuyển hồ sơ sang PKT");
        if (!HasPdvFinalStep(d.WorkflowType))
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không thực hiện bước bàn giao PKT.");
        if (!await settings.IsPktTransferEnabledAsync())
            throw new InvalidOperationException($"Hệ thống đang tắt chức năng chuyển hồ sơ sang PKT. Vui lòng tải lại hồ sơ và lưu tại {dept.Code}.");

        if (d.Status is not (DocumentStatus.PdvPendingTransferPkt or DocumentStatus.PktRejected))
            throw new InvalidOperationException("Hồ sơ không ở trạng thái chờ chuyển sang PKT.");

        var designatedVerifierId = d.PdvFinalVerifierId ?? d.PdvReceiverId;
        if (designatedVerifierId != u)
            throw new UnauthorizedAccessException($"Chỉ cán bộ {PdvStageName(d)} cuối cùng xác nhận đủ chứng từ mới được chuyển hồ sơ sang PKT.");

        var pkt = await departments.GetByCodeAsync(WorkflowConstants.DeptPkt)
            ?? throw new InvalidOperationException("Không tìm thấy phòng PKT trong hệ thống.");

        var isResend = d.Status == DocumentStatus.PktRejected;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        d.Status = DocumentStatus.PktPendingReceive;
        d.CurrentDepartmentId = pkt.Id;
        d.PktTransferredAt = DateTime.UtcNow;
        d.PktTransferredById = u;
        d.PktReceiverId = null;
        d.PktReceivedAt = null;
        d.PktRejectReason = null;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, pkt.Id,
            CirculationAction.PdvTransferredToPkt, DocumentStatus.PktPendingReceive, u,
            isResend
                ? $"NV {PdvStageName(d)} ({user.Name}) chuyển lại toàn bộ hồ sơ sang PKT{extraNote}"
                : $"NV {PdvStageName(d)} ({user.Name}) chuyển toàn bộ hồ sơ sang PKT{extraNote}");
    }

    /// <summary>
    /// Bên tiếp nhận giữ bộ hồ sơ tại phòng, hồ sơ hoàn tất và không mở lại được. Dùng cho luồng PKH → PDV và nội bộ PGD;
    /// luồng tiêu chuẩn chỉ được lưu khi đã tắt chuyển PKT, để kết thúc các hồ sơ còn dở ở bước này.
    /// </summary>
    public async Task PdvStoreAtPdvAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        dept = RequirePdvStageStaff(user, dept, d, "chọn nơi lưu hồ sơ");
        if (!HasPdvFinalStep(d.WorkflowType)
            || (!WorkflowConstants.IsDirectFlow(d.WorkflowType) && await settings.IsPktTransferEnabledAsync()))
            throw new InvalidOperationException("Hồ sơ luồng này không được lưu tại phòng.");

        if (d.Status is not (DocumentStatus.PdvPendingTransferPkt or DocumentStatus.PktRejected))
            throw new InvalidOperationException("Hồ sơ không ở bước chọn nơi lưu.");

        if ((d.PdvFinalVerifierId ?? d.PdvReceiverId) != u)
            throw new UnauthorizedAccessException($"Chỉ cán bộ {PdvStageName(d)} đang giữ hồ sơ mới được chọn nơi lưu.");

        var now = DateTime.UtcNow;
        var afterReject = d.Status == DocumentStatus.PktRejected ? " sau khi PKT từ chối nhận" : "";
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        d.Status = DocumentStatus.Completed;
        d.CompletedAt ??= now;
        d.CompletedByUserId = u;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.Completed, DocumentStatus.Completed, u,
            $"NV {PdvStageName(d)} ({user.Name}) lưu hồ sơ tại {dept.Code}{afterReject} — Hồ sơ Hoàn tất{extraNote}");
    }

    public async Task PktTakeOwnershipAsync(Guid id, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPkt || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ nhân viên phòng PKT mới được tiếp nhận hồ sơ.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (d.Status != DocumentStatus.PktPendingReceive)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái chờ PKT tiếp nhận.");

        d.PktReceiverId = u;
        d.PktReceivedAt = DateTime.UtcNow;
        d.Status = DocumentStatus.PktReceived;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.PktReceived, DocumentStatus.PktReceived, u,
            $"NV PKT ({user.Name}) đã tiếp nhận bộ hồ sơ từ {PdvStageName(d)}");
    }

    public async Task PktConfirmReceiveAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPkt || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ nhân viên phòng PKT mới được xác nhận nhận hồ sơ.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (d.Status != DocumentStatus.PktReceived)
            throw new InvalidOperationException("Vui lòng tiếp nhận hồ sơ tại PKT trước khi xác nhận.");
        if (d.PktReceiverId != u)
            throw new UnauthorizedAccessException("Chỉ cán bộ PKT đã tiếp nhận hồ sơ mới được xác nhận.");

        var now = DateTime.UtcNow;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        d.Status = DocumentStatus.Completed;
        d.PktConfirmedAt = now;
        d.PktConfirmedById = u;
        d.CompletedAt ??= now;
        d.CompletedByUserId = u;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.PktConfirmedReceive, DocumentStatus.Completed, u,
            $"NV PKT ({user.Name}) xác nhận đã nhận đủ bộ hồ sơ — Hồ sơ Hoàn tất{extraNote}");
    }

    public async Task PktRejectReceiveAsync(Guid id, string reason, Guid u)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("Vui lòng nhập lý do từ chối nhận hồ sơ.");

        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPkt || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ nhân viên phòng PKT mới được từ chối nhận hồ sơ.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (d.Status != DocumentStatus.PktReceived)
            throw new InvalidOperationException("Vui lòng tiếp nhận hồ sơ tại PKT trước khi từ chối.");
        if (d.PktReceiverId != u)
            throw new UnauthorizedAccessException("Chỉ cán bộ PKT đã tiếp nhận hồ sơ mới được từ chối.");

        // Trả về bên đã chuyển hồ sơ: PDV, hoặc đúng PGD ở luồng nội bộ.
        var returnCode = WorkflowConstants.IsPgdInternal(d.WorkflowType) ? GetOriginDepartmentCode(d) : WorkflowConstants.DeptPdv;
        var pdv = await departments.GetByCodeAsync(returnCode)
            ?? throw new InvalidOperationException($"Không tìm thấy phòng {returnCode}.");

        var cleanReason = reason.Trim();
        d.Status = DocumentStatus.PktRejected;
        d.CurrentDepartmentId = pdv.Id;
        d.PktRejectReason = cleanReason;
        d.PktRejectedAt = DateTime.UtcNow;
        d.PktRejectedById = u;
        d.PktRejectedByName = user.Name;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, pdv.Id,
            CirculationAction.PktRejectedReceive, DocumentStatus.PktRejected, u,
            $"NV PKT ({user.Name}) từ chối nhận bộ hồ sơ: {cleanReason}");
    }
}