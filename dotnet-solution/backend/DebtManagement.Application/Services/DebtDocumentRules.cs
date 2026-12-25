using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;

namespace DebtManagement.Application.Services;

internal static class DebtDocumentRules
{
    public const string WorkflowStandard = WorkflowConstants.WorkflowStandard;
    public const string WorkflowDirectPdv = WorkflowConstants.WorkflowDirectPdv;
    public const string WorkflowPkhPqln = WorkflowConstants.WorkflowPkhPqln;
    public const string WorkflowPgdInternal = WorkflowConstants.WorkflowPgdInternal;

    public static async Task<(AppUser User, Department? Dept)> GetActorAsync(
        IUserRepository users,
        IDepartmentRepository departments,
        Guid userId)
    {
        var user = await users.GetFreshByIdAsync(userId)
            ?? throw new UnauthorizedAccessException("Không tìm thấy người dùng");
        if (!user.IsActive)
            throw new UnauthorizedAccessException("Tài khoản đã bị khóa. Vui lòng liên hệ Quản trị viên.");
        var dept = user.DepartmentId.HasValue
            ? await departments.GetByIdAsync(user.DepartmentId.Value)
            : null;
        return (user, dept);
    }

    private static bool IsSpecificSalesDept(string? code)
        => !string.IsNullOrWhiteSpace(code)
           && WorkflowConstants.IsSalesDept(code)
           && !string.Equals(code.Trim(), WorkflowConstants.DeptPkh, StringComparison.OrdinalIgnoreCase);

    public static Department? GetOriginDepartment(DebtDocument d)
    {
        // Nội bộ PGD: hồ sơ ở lại PGD ban đầu kể cả khi người tạo đã chuyển phòng.
        if (WorkflowConstants.IsPgdInternal(d.WorkflowType))
        {
            var pgd = d.DebtItems.Select(i => i.SourceDepartment).FirstOrDefault(x => WorkflowConstants.IsPgdDept(x?.Code))
                ?? (WorkflowConstants.IsPgdDept(d.CurrentDepartment?.Code) ? d.CurrentDepartment : null)
                ?? d.History.OrderBy(h => h.CreatedAt).Select(h => h.ToDepartment).FirstOrDefault(x => WorkflowConstants.IsPgdDept(x?.Code));
            if (pgd != null) return pgd;
        }

        if (IsSpecificSalesDept(d.CreatedByUser?.Department?.Code))
            return d.CreatedByUser!.Department;

        if (IsSpecificSalesDept(d.CurrentDepartment?.Code))
            return d.CurrentDepartment;

        var specificItemDept = d.DebtItems
            .Select(i => i.SourceDepartment)
            .FirstOrDefault(dept => dept != null && IsSpecificSalesDept(dept.Code));
        if (specificItemDept != null)
            return specificItemDept;

        if (d.CreatedByUser?.Department != null && WorkflowConstants.IsSalesDept(d.CreatedByUser.Department.Code))
            return d.CreatedByUser.Department;

        if (d.CurrentDepartment != null && WorkflowConstants.IsSalesDept(d.CurrentDepartment.Code))
            return d.CurrentDepartment;

        var fallbackItemDept = d.DebtItems
            .Select(i => i.SourceDepartment)
            .FirstOrDefault(dept => dept != null && WorkflowConstants.IsSalesDept(dept.Code));
        if (fallbackItemDept != null)
            return fallbackItemDept;

        return d.CreatedByUser?.Department ?? d.CurrentDepartment;
    }

    public static string GetOriginDepartmentCode(DebtDocument d)
    {
        var dept = GetOriginDepartment(d);
        if (!string.IsNullOrWhiteSpace(dept?.Code) && WorkflowConstants.IsSalesDept(dept.Code))
            return dept.Code.Trim().ToUpperInvariant();
        return WorkflowConstants.DeptPkh;
    }

    public static string GetSourceDepartmentCode(DebtItem x, Guid? pkhDeptId = null, Guid? pqlnDeptId = null, string? fallbackSalesCode = null)
    {
        if (!string.IsNullOrWhiteSpace(x.SourceDepartment?.Code))
            return x.SourceDepartment.Code.Trim().ToUpperInvariant();
        if (pqlnDeptId.HasValue && x.SourceDepartmentId == pqlnDeptId.Value)
            return WorkflowConstants.DeptPqln;
        return !string.IsNullOrWhiteSpace(fallbackSalesCode)
            ? fallbackSalesCode.Trim().ToUpperInvariant()
            : WorkflowConstants.DeptPkh;
    }

    public static string GetTargetDepartmentCode(DebtItem x, string workflowType, Guid? pqlnDeptId = null, Guid? pdvDeptId = null)
    {
        var wf = NormalizeWorkflowType(workflowType);
        if (WorkflowConstants.IsDirectFlow(wf))
            return WorkflowConstants.DeptPdv;
        if (wf == WorkflowPkhPqln)
            return WorkflowConstants.DeptPqln;

        if (!string.IsNullOrWhiteSpace(x.TargetDepartment?.Code))
            return x.TargetDepartment.Code.Trim().ToUpperInvariant();

        if (x.TargetDepartmentId.HasValue)
        {
            if (pdvDeptId.HasValue && x.TargetDepartmentId.Value == pdvDeptId.Value) return WorkflowConstants.DeptPdv;
            if (pqlnDeptId.HasValue && x.TargetDepartmentId.Value == pqlnDeptId.Value) return WorkflowConstants.DeptPqln;
        }

        var srcCode = GetSourceDepartmentCode(x, null, pqlnDeptId);
        return srcCode == WorkflowConstants.DeptPqln ? WorkflowConstants.DeptPdv : WorkflowConstants.DeptPqln;
    }

    public static bool CanViewDebtItem(
        AppUser user,
        string? viewerDeptCode,
        DebtItem item,
        string workflowType,
        Guid? pkhDeptId = null,
        Guid? pqlnDeptId = null,
        Guid? pdvDeptId = null,
        string? docOriginSalesCode = null)
    {
        if (WorkflowConstants.IsGlobalViewer(user.Role, viewerDeptCode))
            return true;

        if (string.IsNullOrWhiteSpace(viewerDeptCode))
            return false;

        var viewer = viewerDeptCode.Trim().ToUpperInvariant();
        var source = GetSourceDepartmentCode(item, pkhDeptId, pqlnDeptId, docOriginSalesCode);
        var target = GetTargetDepartmentCode(item, workflowType, pqlnDeptId, pdvDeptId);

        if (viewer == source || viewer == target)
            return true;

        if (source == WorkflowConstants.DeptPkh
            && WorkflowConstants.IsSalesDept(viewer)
            && string.Equals(docOriginSalesCode, viewer, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static bool IsItemCompleted(DebtItem x, string workflowType, Guid? pkhDeptId = null, Guid? pqlnDeptId = null, Guid? pdvDeptId = null)
    {
        if (!x.IsSupplemented) return false;

        var targetCode = GetTargetDepartmentCode(x, workflowType, pqlnDeptId, pdvDeptId);
        return targetCode switch
        {
            WorkflowConstants.DeptPdv => x.IsVerifiedByPdv,
            WorkflowConstants.DeptPqln => x.IsVerifiedByPqln,
            _ => true
        };
    }

    /// <summary>
    /// Luồng tiêu chuẩn: chứng từ khối bán hàng nợ PQLN mà PQLN chưa xác nhận đã nhận.
    /// Còn chứng từ loại này thì PQLN chưa được trả chứng từ của mình cho PDV.
    /// </summary>
    public static List<DebtItem> GetSalesItemsAwaitingPqln(IEnumerable<DebtItem> items, string workflowType, Guid pqlnDeptId)
        => NormalizeWorkflowType(workflowType) != WorkflowStandard
            ? []
            : items.Where(x => GetSourceDepartmentCode(x, null, pqlnDeptId) != WorkflowConstants.DeptPqln
                               && GetTargetDepartmentCode(x, workflowType, pqlnDeptId) == WorkflowConstants.DeptPqln
                               && !(x.IsSupplemented && x.IsVerifiedByPqln)).ToList();

    /// <summary>Chứng từ khối bán hàng còn nợ PQLN mà PQLN chưa mượn sang để nợ PDV.</summary>
    public static List<DebtItem> GetUnborrowedSalesItems(IEnumerable<DebtItem> items, string workflowType, Guid pqlnDeptId)
    {
        var all = items.ToList();
        return GetSalesItemsAwaitingPqln(all, workflowType, pqlnDeptId)
            .Where(x => all.All(y => y.BorrowedFromItemId != x.Id)).ToList();
    }

    /// <summary>Bản mượn luôn mang tên, số lượng và ghi chú của chứng từ gốc.</summary>
    public static void CopyToBorrowed(DebtItem original, DebtItem borrowed)
    {
        borrowed.ItemName = original.ItemName;
        borrowed.Quantity = original.Quantity;
        borrowed.Notes = original.Notes;
    }

    public static int SupplementedCount(DebtDocument d, Guid? pkhDeptId = null, Guid? pqlnDeptId = null, Guid? pdvDeptId = null)
        => d.DebtItems.Count(x => IsItemCompleted(x, d.WorkflowType, pkhDeptId, pqlnDeptId, pdvDeptId));

    public static string NormalizeCustomerType(string? raw)
        => string.Equals(raw?.Trim(), "individual", StringComparison.OrdinalIgnoreCase)
            ? "individual"
            : "company";

    public static string NormalizeWorkflowType(string? raw)
    {
        var trimmed = raw?.Trim();
        if (string.Equals(trimmed, WorkflowDirectPdv, StringComparison.OrdinalIgnoreCase))
            return WorkflowDirectPdv;
        if (string.Equals(trimmed, WorkflowPkhPqln, StringComparison.OrdinalIgnoreCase))
            return WorkflowPkhPqln;
        if (WorkflowConstants.IsPgdInternal(trimmed))
            return WorkflowPgdInternal;
        return WorkflowStandard;
    }

    public static string NormalizeSalesTargetDeptCode(string workflowType)
    {
        var wf = NormalizeWorkflowType(workflowType);
        if (WorkflowConstants.IsDirectFlow(wf))
            return WorkflowConstants.DeptPdv;

        // Luồng PKH → PQLN và luồng tiêu chuẩn: hồ sơ phải đi qua PQLN nên khối bán hàng chỉ được nợ PQLN.
        return WorkflowConstants.DeptPqln;
    }

    /// <summary>
    /// Luồng tiêu chuẩn: đưa mọi chứng từ do khối bán hàng nợ về đúng chiều nợ PQLN
    /// (hồ sơ đổi từ luồng chuyển thẳng PDV sang, hoặc tạo trước khi có quy tắc này).
    /// </summary>
    public static void EnforceStandardSalesTarget(DebtDocument d, Guid? pqlnDeptId)
    {
        if (!pqlnDeptId.HasValue || NormalizeWorkflowType(d.WorkflowType) != WorkflowStandard)
            return;

        foreach (var item in d.DebtItems)
        {
            if (GetSourceDepartmentCode(item, null, pqlnDeptId) != WorkflowConstants.DeptPqln)
                item.TargetDepartmentId = pqlnDeptId;
        }
    }

    /// <summary>
    /// Luồng có bước cuối do PDV thực hiện khi đủ chứng từ: luồng tiêu chuẩn phải chuyển PKT,
    /// luồng PKH → PDV và nội bộ PGD thì bên tiếp nhận chọn lưu hồ sơ tại phòng hoặc chuyển PKT.
    /// Bước này chỉ có khi bật cài đặt <see cref="SystemSettingService.PktTransferEnabledKey"/>; khi tắt, đủ chứng từ là hoàn tất.
    /// </summary>
    public static bool HasPdvFinalStep(string? workflowType)
        => NormalizeWorkflowType(workflowType) is WorkflowStandard or WorkflowDirectPdv or WorkflowPgdInternal;

    /// <summary>
    /// Cán bộ thuộc bên tiếp nhận ở chặng PDV: nhân viên PDV, hoặc cán bộ tác nghiệp của đúng PGD ở luồng nội bộ.
    /// </summary>
    public static bool IsPdvStageStaff(AppUser user, Department? dept, DebtDocument d)
        => WorkflowConstants.IsPgdInternal(d.WorkflowType)
            ? WorkflowConstants.IsPgdCounter(user.Role, dept?.Code)
              && string.Equals(dept!.Code.Trim(), GetOriginDepartmentCode(d), StringComparison.OrdinalIgnoreCase)
            : dept?.Code == WorkflowConstants.DeptPdv && user.Role == WorkflowConstants.RoleStaff;

    /// <summary>Tên bên tiếp nhận ở chặng PDV, dùng trong thông báo và lịch sử: "PDV" hoặc "tác nghiệp PGD_CD".</summary>
    public static string PdvStageName(DebtDocument d)
        => WorkflowConstants.IsPgdInternal(d.WorkflowType)
            ? $"tác nghiệp {GetOriginDepartmentCode(d)}"
            : WorkflowConstants.DeptPdv;

    /// <summary>
    /// Thời điểm PDV chọn "Lưu tại PDV" (luồng PKH → PDV); null nếu chưa chọn, đã chuyển PKT,
    /// hoặc hồ sơ cũ tự hoàn tất trước khi có bước chọn nơi lưu.
    /// </summary>
    public static DateTime? GetStoredAtPdvUtc(DebtDocument d)
    {
        if (d.Status != DocumentStatus.Completed || d.PktConfirmedAt.HasValue || !HadStorageChoice(d))
            return null;

        return d.History
            .Where(h => h.Action == CirculationAction.Completed && h.StatusAfter == DocumentStatus.Completed)
            .Select(h => (DateTime?)h.CreatedAt)
            .Max() ?? d.CompletedAt;
    }

    /// <summary>Hồ sơ đã từng tới bước chờ PDV chọn nơi lưu / chuyển PKT.</summary>
    public static bool HadStorageChoice(DebtDocument d) => GetFinalStepEnteredUtc(d).HasValue;

    /// <summary>Thời điểm hồ sơ vào bước chờ PDV chọn nơi lưu / chuyển PKT; null nếu chưa vào.</summary>
    public static DateTime? GetFinalStepEnteredUtc(DebtDocument d)
        => d.History
            .Where(h => h.StatusAfter == DocumentStatus.PdvPendingTransferPkt)
            .Select(h => (DateTime?)h.CreatedAt)
            .Min();

    public static bool CanView(AppUser user, Department? dept, DebtDocument d)
    {
        if (WorkflowConstants.IsGlobalViewer(user.Role, dept?.Code)) return true;

        var code = dept?.Code?.Trim().ToUpperInvariant();
        var wf = NormalizeWorkflowType(d.WorkflowType);

        if (code == WorkflowConstants.DeptPqln && WorkflowConstants.IsDirectFlow(wf))
            return false;

        if (code == WorkflowConstants.DeptPdv && (wf is WorkflowPkhPqln or WorkflowPgdInternal))
            return false;

        // Cán bộ tác nghiệp PGD: chỉ hồ sơ nội bộ của PGD mình đang chờ nhận hoặc do mình giữ.
        if (user.Role == WorkflowConstants.RolePgdCounter)
            return wf == WorkflowPgdInternal
                && IsPdvStageStaff(user, dept, d)
                && (d.Status == DocumentStatus.PdvPendingReceive || d.PdvReceiverId == user.Id);

        if (user.Role == WorkflowConstants.RoleManager)
        {
            if (code == WorkflowConstants.DeptPqln)
            {
                return d.CurrentDepartmentId == dept?.Id
                    || d.Status is DocumentStatus.PqlnPendingReceive
                        or DocumentStatus.PqlnReceived
                        or DocumentStatus.PqlnPendingSup
                        or DocumentStatus.PqlnApproved
                        or DocumentStatus.ReturnedToPqln
                        or DocumentStatus.PdvPendingReceive
                        or DocumentStatus.PdvReceived
                        or DocumentStatus.PdvEntryPosted
                        or DocumentStatus.PdvEntryApproved
                        or DocumentStatus.Completed;
            }

            if (code == WorkflowConstants.DeptPdv)
            {
                return d.CurrentDepartmentId == dept?.Id
                    || d.Status is DocumentStatus.PdvPendingReceive
                        or DocumentStatus.PdvReceived
                        or DocumentStatus.PdvEntryPosted
                        or DocumentStatus.PdvEntryApproved
                        or DocumentStatus.PdvPendingTransferPkt
                        or DocumentStatus.PktPendingReceive
                        or DocumentStatus.PktReceived
                        or DocumentStatus.PktRejected
                        or DocumentStatus.Completed;
            }

            if (WorkflowConstants.IsSalesDept(code))
            {
                var originCode = GetOriginDepartmentCode(d);
                return string.Equals(originCode, code, StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        if (WorkflowConstants.IsSalesDept(code)) return d.CreatedByUserId == user.Id;
        if (code == WorkflowConstants.DeptPqln) return (d.CurrentDepartmentId == dept?.Id && d.Status == DocumentStatus.PqlnPendingReceive) || d.PqlnReceiverId == user.Id;
        if (code == WorkflowConstants.DeptPdv) return (d.CurrentDepartmentId == dept?.Id && d.Status == DocumentStatus.PdvPendingReceive) || d.PdvReceiverId == user.Id;
        return false;
    }

    public static bool CanEdit(AppUser user, Department? dept, DebtDocument d)
    {
        if (user.Role is WorkflowConstants.RoleAdmin or WorkflowConstants.RoleManager or WorkflowConstants.RolePgdCounter) return false;
        var code = dept?.Code;
        if (WorkflowConstants.IsSalesDept(code))
            return d.CreatedByUserId == user.Id
                && d.CurrentDepartmentId == dept!.Id
                && d.Status is DocumentStatus.PkhPendingSup or DocumentStatus.ReturnedToPkh;
        if (code == WorkflowConstants.DeptPqln && NormalizeWorkflowType(d.WorkflowType) is WorkflowStandard or WorkflowPkhPqln)
            return d.CurrentDepartmentId == dept?.Id
                && ((d.Status == DocumentStatus.PqlnPendingReceive)
                    || (d.PqlnReceiverId == user.Id && d.Status is DocumentStatus.PqlnReceived or DocumentStatus.ReturnedToPqln));
        return false;
    }

    public static DebtDocumentDto Map(
        DebtDocument d,
        Guid? pkhDeptId = null,
        Guid? pqlnDeptId = null,
        Guid? pdvDeptId = null,
        AppUser? viewer = null,
        string? viewerDeptCode = null)
    {
        var originDept = GetOriginDepartment(d);
        var originCode = GetOriginDepartmentCode(d);
        var originName = originDept?.Name ?? WorkflowConstants.GetDepartmentDisplayName(originCode);

        var visibleItems = viewer == null
            ? d.DebtItems.ToList()
            : d.DebtItems.Where(x => CanViewDebtItem(viewer, viewerDeptCode, x, d.WorkflowType, pkhDeptId, pqlnDeptId, pdvDeptId, originCode)).ToList();

        return new(
            d.Id, d.DocumentNumber, d.CustomerName, d.CustomerCif,
            NormalizeCustomerType(d.CustomerType),
            NormalizeWorkflowType(d.WorkflowType),
            d.IssueDate.ToString("yyyy-MM-dd"),
            d.CurrentDepartmentId, d.CurrentDepartment?.Name, d.CurrentDepartment?.Code,
            d.Status.ToString(), d.Priority.ToString().ToLower(),
            d.Notes, d.HasDebtDocuments,
            d.CreatedByUserId, d.CreatedByUser?.Name,
            d.PqlnReceiverId, d.PqlnReceiver?.Name, d.PqlnReceivedAt,
            d.PdvReceiverId, d.PdvReceiver?.Name, d.PdvReceivedAt,
            d.EntryPostedAt, d.CompletedAt,
            visibleItems.Count,
            visibleItems.Count(x => IsItemCompleted(x, d.WorkflowType, pkhDeptId, pqlnDeptId, pdvDeptId)),
            d.CreatedAt, d.UpdatedAt,
            d.ReturnReason, d.ReturnedAt, d.ReturnedByUserId, d.ReturnedByUserName, d.ReturnedFromDepartmentCode,
            originCode, originName,
            d.PdvFinalVerifierId, d.PdvFinalVerifier?.Name,
            d.PktTransferredAt, d.PktConfirmedAt,
            d.PktRejectReason, d.PktRejectedAt, d.PktRejectedByName,
            d.PktReceiverId, d.PktReceiver?.Name, d.PktReceivedAt);
    }

    public static DebtItemDto Item(
        DebtItem x,
        string? pqlnVerifierName = null,
        string? pdvVerifierName = null,
        string? fallbackTargetCode = null,
        string? fallbackTargetName = null) => new(
        x.Id, x.DebtDocumentId, x.ItemName, x.Quantity, x.IsSupplemented,
        x.SupplementedAt, x.SupplementedByUserId, x.SupplementedByUser?.Name, x.Notes,
        x.SourceDepartmentId, x.SourceDepartment?.Name, x.SourceDepartment?.Code,
        x.CreatedByUserId, x.CreatedByUser?.Name, x.CreatedAt,
        x.IsVerifiedByPqln, x.PqlnVerifiedAt, x.PqlnVerifiedByUserId, pqlnVerifierName,
        x.IsVerifiedByPdv, x.PdvVerifiedAt, x.PdvVerifiedByUserId, pdvVerifierName,
        x.LastRejectReason, x.RejectedAt, x.RejectedByUserId, x.RejectedByUserName, x.RejectedByDepartmentCode,
        x.TargetDepartmentId, x.TargetDepartment?.Name ?? fallbackTargetName, x.TargetDepartment?.Code ?? fallbackTargetCode,
        x.BorrowedFromItemId);

    public static CirculationHistoryDto Hist(CirculationHistory x, string? overrideNotes = null) => new(
        x.Id, x.FromDepartmentId, x.FromDepartment?.Name,
        x.ToDepartmentId, x.ToDepartment?.Name,
        x.Action.ToString(), x.StatusAfter?.ToString(),
        x.PerformedByUserId, x.PerformedByUser?.Name,
        overrideNotes ?? x.Notes, x.CreatedAt);

    public static EditLogDto Log(DocumentEditLog x) => new(
        x.Id, x.EditedByUserId, x.EditedByUser?.Name, x.ChangesJson, x.CreatedAt);
}