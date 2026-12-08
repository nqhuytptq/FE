using DebtManagement.Shared.Constants;
using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using static DebtManagement.Application.Services.DebtDocumentRules;

namespace DebtManagement.Application.Services;

public class DebtWorkflowService(
    IDebtDocumentRepository docs,
    IDepartmentRepository departments,
    IUserRepository users,
    IDocumentAuditService audit) : IDebtWorkflowService
{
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

        if (wf == WorkflowDirectPdv)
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
            throw new UnauthorizedAccessException("Chỉ chuyên viên phòng PQLN mới được tiếp nhận hồ sơ.");

        var d = await docs.GetByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (NormalizeWorkflowType(d.WorkflowType) == WorkflowDirectPdv)
            throw new InvalidOperationException("Hồ sơ luồng chuyển thẳng PDV không đi qua PQLN.");
        if (d.Status != DocumentStatus.PqlnPendingReceive)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái chờ PQLN tiếp nhận.");

        d.Status = DocumentStatus.PqlnReceived;
        d.PqlnReceiverId = u;
        d.PqlnReceivedAt = DateTime.UtcNow;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.PqlnReceived, DocumentStatus.PqlnReceived, u,
            $"NV PQLN ({user.Name}) tiếp nhận thụ lý hồ sơ");
    }

    public async Task PqlnSubmitSupAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPqln || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ chuyên viên phòng PQLN mới được hoàn tất xử lý PQLN.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        var wf = NormalizeWorkflowType(d.WorkflowType);
        if (wf == WorkflowDirectPdv)
            throw new InvalidOperationException("Hồ sơ luồng chuyển thẳng PDV không đi qua PQLN.");
        if (d.Status is not (DocumentStatus.PqlnReceived or DocumentStatus.ReturnedToPqln))
            throw new InvalidOperationException("Hồ sơ không ở trạng thái PQLN đang thụ lý.");
        if (d.PqlnReceiverId != u)
            throw new UnauthorizedAccessException("Chỉ cán bộ PQLN đang thụ lý hồ sơ này mới được thực hiện.");

        var pkh = await departments.GetByCodeAsync(WorkflowConstants.DeptPkh);
        var pqln = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdv = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var now = DateTime.UtcNow;
        var extraNote = string.IsNullOrWhiteSpace(n) ? "" : $" — {n.Trim()}";

        if (wf == WorkflowPkhPqln)
        {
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

        d.Status = DocumentStatus.PdvPendingReceive;
        d.CurrentDepartmentId = pdv.Id;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, pdv.Id,
            CirculationAction.PqlnSubmittedSup, DocumentStatus.PdvPendingReceive, u,
            $"NV PQLN hoàn tất xử lý và chuyển hồ sơ sang PDV{extraNote}");
    }

    public async Task PqlnSupApproveAsync(Guid id, string? n, Guid u)
    {
        // Giữ lại xử lý dự phòng cho hồ sơ cũ nếu còn kẹt ở trạng thái PqlnPendingSup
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
        if (dept?.Code != WorkflowConstants.DeptPdv || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ chuyên viên phòng PDV mới được tiếp nhận hồ sơ.");

        var d = await docs.GetByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (NormalizeWorkflowType(d.WorkflowType) == WorkflowPkhPqln)
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không đi qua PDV.");
        if (d.Status != DocumentStatus.PdvPendingReceive)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái chờ PDV tiếp nhận.");

        d.Status = DocumentStatus.PdvReceived;
        d.PdvReceiverId = u;
        d.PdvReceivedAt = DateTime.UtcNow;
        await docs.UpdateAsync(d);

        await audit.AddHistoryAsync(
            id, dept.Id, dept.Id,
            CirculationAction.PdvReceived, DocumentStatus.PdvReceived, u,
            $"NV PDV ({user.Name}) tiếp nhận thụ lý hồ sơ");
    }

    public async Task PdvPostEntryAsync(Guid id, string? n, Guid u)
    {
        var (user, dept) = await GetActorAsync(users, departments, u);
        if (dept?.Code != WorkflowConstants.DeptPdv || user.Role != WorkflowConstants.RoleStaff)
            throw new UnauthorizedAccessException("Chỉ chuyên viên phòng PDV mới được xác nhận đi bút toán.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        if (NormalizeWorkflowType(d.WorkflowType) == WorkflowConstants.WorkflowPkhPqln)
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không đi qua PDV.");
        if (d.Status != DocumentStatus.PdvReceived)
            throw new InvalidOperationException("Hồ sơ không ở trạng thái PDV đang thụ lý.");
        if (d.PdvReceiverId != u)
            throw new UnauthorizedAccessException("Chỉ cán bộ PDV đang thụ lý hồ sơ này mới được thực hiện.");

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
            d.Status = DocumentStatus.Completed;
            d.CompletedAt = now;
            d.CompletedByUserId = u;
            await docs.UpdateAsync(d);

            await audit.AddHistoryAsync(
                id, dept.Id, dept.Id,
                CirculationAction.Completed, DocumentStatus.Completed, u,
                $"NV PDV xác nhận đi bút toán — Toàn bộ chứng từ nợ đã đủ, hồ sơ Hoàn tất{extraNote}");
        }
        else
        {
            d.Status = DocumentStatus.PdvEntryApproved;
            await docs.UpdateAsync(d);

            await audit.AddHistoryAsync(
                id, dept.Id, dept.Id,
                CirculationAction.PdvEntryPosted, DocumentStatus.PdvEntryApproved, u,
                $"NV PDV xác nhận đi bút toán (Đang chờ bổ sung & xác nhận đủ chứng từ nợ){extraNote}");
        }
    }

    public async Task PdvSupApproveAsync(Guid id, string? n, Guid u)
    {
        // Giữ lại xử lý dự phòng cho hồ sơ cũ nếu còn kẹt ở trạng thái PdvEntryPosted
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
        d.Status = allDone ? DocumentStatus.Completed : DocumentStatus.PdvEntryApproved;
        if (allDone)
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
        else if (actorCode == WorkflowConstants.DeptPqln
                 && wf != WorkflowDirectPdv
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
                 && wf != WorkflowPkhPqln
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
            $"Trả lại hồ sơ từ {actorCode} về {targetCode}: {reason}");
    }

    public async Task ReassignReceiverAsync(Guid id, Guid newReceiverId, string targetDepartmentCode, string? reason, Guid u)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("Vui lòng nhập lý do điều chuyển cán bộ tiếp nhận.");

        var (actor, actorDept) = await GetActorAsync(users, departments, u);
        var targetCode = targetDepartmentCode.Trim().ToUpperInvariant();
        if (targetCode is not (WorkflowConstants.DeptPqln or WorkflowConstants.DeptPdv))
            throw new InvalidOperationException("Chỉ hỗ trợ đổi cán bộ tiếp nhận tại PQLN hoặc PDV.");

        var isAllowedActor = actor.Role == WorkflowConstants.RoleAdmin
            || (actor.Role == WorkflowConstants.RoleManager
                && string.Equals(actorDept?.Code, targetCode, StringComparison.OrdinalIgnoreCase));
        if (!isAllowedActor)
            throw new UnauthorizedAccessException($"Chỉ Quản trị viên hoặc Lãnh đạo {targetCode} mới được đổi người tiếp nhận.");

        var d = await docs.GetDetailByIdAsync(id) ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");
        var wf = NormalizeWorkflowType(d.WorkflowType);
        if (targetCode == WorkflowConstants.DeptPqln && wf == WorkflowDirectPdv)
            throw new InvalidOperationException("Hồ sơ luồng chuyển thẳng PDV không có cán bộ PQLN.");
        if (targetCode == WorkflowConstants.DeptPdv && wf == WorkflowPkhPqln)
            throw new InvalidOperationException("Hồ sơ luồng PKH → PQLN không có cán bộ PDV.");

        var newReceiver = await users.GetByIdAsync(newReceiverId)
            ?? throw new InvalidOperationException("Không tìm thấy nhân viên được chọn.");
        var newReceiverDept = newReceiver.DepartmentId.HasValue
            ? await departments.GetByIdAsync(newReceiver.DepartmentId.Value)
            : null;

        if (!newReceiver.IsActive
            || newReceiver.Role != WorkflowConstants.RoleStaff
            || !string.Equals(newReceiverDept?.Code, targetCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Cán bộ thay thế phải là chuyên viên (staff) đang hoạt động thuộc phòng {targetCode}.");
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
        else
        {
            var currentReceiverId = d.PdvReceiverId
                ?? throw new InvalidOperationException("Hồ sơ chưa có cán bộ PDV tiếp nhận để thay đổi.");
            if (currentReceiverId == newReceiver.Id)
                throw new InvalidOperationException("Cán bộ được chọn đang là người tiếp nhận hồ sơ này.");

            oldReceiverName = d.PdvReceiver?.Name
                ?? (await users.GetByIdAsync(currentReceiverId))?.Name
                ?? "Chưa rõ";

            d.PdvReceiverId = newReceiver.Id;
            d.PdvReceiver = newReceiver;
        }

        await docs.UpdateAsync(d);

        var targetDept = await departments.GetByCodeAsync(targetCode);
        var deptIdForAudit = targetDept?.Id ?? d.CurrentDepartmentId;
        await audit.AddHistoryAsync(
            id, deptIdForAudit, deptIdForAudit,
            CirculationAction.ReceiverReassigned, d.Status, u,
            $"Đổi cán bộ tiếp nhận ({targetCode}): {oldReceiverName} → {newReceiver.Name}. Lý do: {reason.Trim()}");
    }
}