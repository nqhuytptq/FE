using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using static DebtManagement.Shared.Constants.WorkflowConstants;

namespace DebtManagement.BlazorApp.Models;

public static class DebtUiHelpers
{
    public static readonly int[] PageSizeOptions = [10, 20, 50];

    public static string GetInitials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "?";
        var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
            return parts[0][..1].ToUpperInvariant();
        return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
    }

    public static string RoleLabel(string? role) => role?.Trim().ToLowerInvariant() switch
    {
        RoleAdmin => "Quản trị viên (Admin)",
        RoleManager => "Lãnh đạo phòng (SUP)",
        RoleStaff => "Nhân viên (Staff)",
        RolePgdCounter => "Cán bộ tác nghiệp (PGD)",
        _ => string.IsNullOrWhiteSpace(role) ? "—" : role
    };

    public static string WorkflowBadgeText(string? workflowType) => workflowType switch
    {
        WorkflowDirectPdv => "Chuyển thẳng PDV",
        WorkflowPkhPqln => "Luồng PKH → PQLN",
        WorkflowPgdInternal => "Nội bộ PGD",
        _ => "Tiêu chuẩn"
    };

    /// <summary>
    /// Người xem có thấy các bước chuyển PKT không. Luồng nội bộ PGD: tác nghiệp và lãnh đạo PGD thấy,
    /// cán bộ tạo hồ sơ chỉ thấy "Hoàn tất" khi đủ chứng từ, giống khối bán hàng ở các luồng khác.
    /// </summary>
    public static bool CanSeePktWorkflow(string? deptCode, string? role = null, string? workflowType = null)
    {
        if (IsPgdInternal(workflowType) && IsPgdDept(deptCode))
            return role is RoleManager or RolePgdCounter or RoleAdmin;

        if (string.IsNullOrWhiteSpace(deptCode) && string.IsNullOrWhiteSpace(role))
            return true;

        if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
            return true;

        return string.Equals(deptCode, DeptPdv, StringComparison.OrdinalIgnoreCase)
            || string.Equals(deptCode, DeptPkt, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPktTransitionStatus(string? status) =>
        status is "PdvPendingTransferPkt" or "PktPendingReceive" or "PktReceived" or "PktRejected";

    public static string EffectiveStatusForViewer(string status, string? deptCode, string? role = null, string? workflowType = null) =>
        !CanSeePktWorkflow(deptCode, role, workflowType) && IsPktTransitionStatus(status)
            ? "Completed"
            : status;

    /// <summary>Phòng đang giữ hồ sơ theo quyền người xem: không thấy bước PKT thì coi như hồ sơ còn ở bên tiếp nhận.</summary>
    public static string? EffectiveDeptCode(DebtDocumentDto d, string? deptCode, string? role) =>
        !CanSeePktWorkflow(deptCode, role, d.WorkflowType) && (IsPktTransitionStatus(d.Status) || d.CurrentDepartmentCode == DeptPkt)
            ? (IsPgdInternal(d.WorkflowType) ? d.OriginDepartmentCode : DeptPdv)
            : d.CurrentDepartmentCode;

    /// <summary>Tên phòng nợ / phòng được nợ để hiển thị: ở luồng nội bộ PGD hai bên cùng phòng nên ghi tên bộ phận.</summary>
    public static string DebtSourceLabel(string sourceCode, string? workflowType)
        => IsPgdInternal(workflowType) ? CreditUnitName : sourceCode;

    public static string DebtTargetLabel(string targetCode, string? workflowType)
        => IsPgdInternal(workflowType) ? CounterUnitName : targetCode;

    /// <summary>
    /// Nhãn trạng thái hồ sơ; với luồng PKH → PDV và nội bộ PGD, phòng thấy bước PKT biết thêm hồ sơ lưu ở đâu.
    /// Chỉ hồ sơ đã qua bước chọn nơi lưu mới có người xác nhận cuối (finalVerifierId); hồ sơ tự hoàn tất chỉ ghi "Hoàn tất".
    /// </summary>
    public static string DocumentStatusLabel(
        string status, string? workflowType, DateTime? pktConfirmedAt, Guid? finalVerifierId, bool pktEnabled, string? deptCode, string? role)
    {
        if (IsDirectFlow(workflowType) && status == "Completed" && finalVerifierId.HasValue && CanSeePktWorkflow(deptCode, role, workflowType))
            return pktConfirmedAt.HasValue ? "Hoàn tất · Đã chuyển PKT"
                : IsPgdInternal(workflowType) ? "Hoàn tất · Lưu tại PGD" : "Hoàn tất · Lưu tại PDV";
        return StatusLabel(status, pktEnabled, deptCode, role, workflowType);
    }

    public static string StatusLabel(string status, bool pktEnabled, string? deptCode = null, string? role = null, string? workflowType = null)
    {
        var eff = EffectiveStatusForViewer(status, deptCode, role, workflowType);
        if (!pktEnabled && eff == "PdvPendingTransferPkt")
            return IsPgdInternal(workflowType) ? "Đủ CT · Chờ lưu tại PGD" : "Đủ CT · Chờ lưu tại PDV";
        if (IsDirectFlow(workflowType) && eff == "PdvPendingTransferPkt")
            return "Đủ CT · Chờ chọn nơi lưu";
        if (IsPgdInternal(workflowType) && eff == "PdvPendingReceive")
            return "Chờ tác nghiệp nhận";
        if (IsPgdInternal(workflowType) && eff == "PdvReceived")
            return "Tác nghiệp đang xử lý";
        return eff switch
        {
            "PkhPendingSup" => "Chờ SUP duyệt",
            "ReturnedToPkh" => "Trả về phòng tạo",
            "PqlnPendingReceive" => "Chờ PQLN nhận",
            "PqlnReceived" => "PQLN đang xử lý",
            "ReturnedToPqln" => "Trả về PQLN",
            "PqlnPendingSup" => "Chờ SUP PQLN duyệt",
            "PqlnApproved" => "PQLN đã xử lý · Chờ CT",
            "PdvPendingReceive" => "Chờ PDV nhận",
            "PdvReceived" => "PDV đang xử lý",
            "PdvEntryPosted" => "Chờ SUP PDV duyệt",
            "PdvEntryApproved" => "Đã đi bút toán · Chờ CT",
            "PdvPendingTransferPkt" => "Đủ CT · Chờ chuyển PKT",
            "PktPendingReceive" => "Chờ PKT nhận hồ sơ",
            "PktReceived" => "PKT đang xử lý",
            "PktRejected" => "PKT từ chối nhận",
            "Completed" => "Hoàn tất",
            _ => eff
        };
    }

    public static string StatusPillClass(string status, string? deptCode = null, string? role = null, string? workflowType = null)
    {
        var eff = EffectiveStatusForViewer(status, deptCode, role, workflowType);
        return eff switch
        {
            "PkhPendingSup" or "PqlnPendingReceive" or "PdvPendingReceive" or "PktPendingReceive" => "pill-amber",
            "PqlnReceived" or "PqlnPendingSup" or "PqlnApproved"
                or "PdvReceived" or "PdvEntryPosted" or "PdvEntryApproved"
                or "PdvPendingTransferPkt" or "PktReceived" => "pill-blue",
            "Completed" => "pill-green",
            _ => "pill-amber"
        };
    }

    public static string CurrentHandlerText(DebtDocumentDto d, string? deptCode = null, string? role = null)
    {
        var eff = EffectiveStatusForViewer(d.Status, deptCode, role, d.WorkflowType);
        return eff switch
        {
            "PkhPendingSup" => $"SUP {d.OriginDepartmentCode ?? DeptPkh}",
            "ReturnedToPkh" => d.CreatedByUserName ?? "—",
            "PqlnPendingReceive" => "Chờ PQLN nhận",
            "PqlnReceived" or "ReturnedToPqln" or "PqlnApproved" => d.PqlnReceiverName ?? "—",
            "PqlnPendingSup" => "SUP PQLN",
            "PdvPendingReceive" => IsPgdInternal(d.WorkflowType) ? "Chờ tác nghiệp nhận" : "Chờ PDV nhận",
            "PdvReceived" or "PdvEntryApproved" => d.PdvReceiverName ?? "—",
            "PdvPendingTransferPkt" or "PktRejected" => d.PdvFinalVerifierName ?? d.PdvReceiverName ?? "—",
            "PktPendingReceive" => "Chờ PKT nhận",
            "PktReceived" => d.PktReceiverName ?? "—",
            "PdvEntryPosted" => "SUP PDV",
            "Completed" => "Đã hoàn tất",
            _ => "—"
        };
    }

    public static string? GetMyActionLabel(DebtDocumentDto d, Guid? userId, string? deptCode, string? role)
    {
        if (userId == null || string.IsNullOrWhiteSpace(deptCode) || string.IsNullOrWhiteSpace(role))
            return null;

        var dept = deptCode.Trim().ToUpperInvariant();
        var origin = (d.OriginDepartmentCode ?? DeptPkh).Trim().ToUpperInvariant();
        var wf = d.WorkflowType;

        if (role == RoleManager)
        {
            if (IsSalesDept(dept) && dept == origin && d.Status == "PkhPendingSup")
                return "Duyệt hồ sơ";
            return null;
        }

        // Tác nghiệp PGD làm các việc của PDV nhưng chỉ với hồ sơ nội bộ của PGD mình
        var isCounter = IsPgdCounter(role, dept);
        if (isCounter ? !IsPgdInternal(wf) || dept != origin : role != RoleStaff)
            return null;

        if (!isCounter && IsSalesDept(dept) && d.CreatedByUserId == userId)
        {
            if (d.Status == "ReturnedToPkh")
                return "Gửi lại SUP";
            if (d.TotalDebtItems > d.SupplementedDebtItems)
                return GetSalesDebtAction(d);
            return null;
        }

        if (dept == DeptPqln && !IsDirectFlow(wf))
        {
            if (d.Status == "PqlnPendingReceive")
                return "Tiếp nhận";
            if (d.PqlnReceiverId == userId)
            {
                if (d.Status is "PqlnReceived" or "ReturnedToPqln")
                    return wf == WorkflowPkhPqln ? "Hoàn tất PQLN" : "Xử lý & chuyển";
                if (d.TotalDebtItems > d.SupplementedDebtItems)
                    return GetPqlnDebtAction(d);
            }
            return null;
        }

        if (isCounter || (dept == DeptPdv && wf != WorkflowPkhPqln && !IsPgdInternal(wf)))
        {
            if (d.Status == "PdvPendingReceive")
                return "Tiếp nhận";

            var finalVerifier = d.PdvFinalVerifierId ?? d.PdvReceiverId;
            if (finalVerifier == userId)
            {
                if (!d.PktTransferEnabled && d.Status is "PdvPendingTransferPkt" or "PktRejected")
                    return isCounter ? "Lưu tại PGD" : "Lưu tại PDV";
                if (d.Status == "PdvPendingTransferPkt")
                    return IsDirectFlow(wf) ? "Chọn nơi lưu" : "Chuyển PKT";
                if (d.Status == "PktRejected")
                    return IsDirectFlow(wf) ? "Chọn lại nơi lưu" : "Chuyển lại PKT";
            }

            if (d.PdvReceiverId == userId)
            {
                if (d.Status == "PdvReceived")
                    return "Đi bút toán";
                if (d.TotalDebtItems > d.SupplementedDebtItems)
                    return GetPdvDebtAction(d);
            }
            return null;
        }

        if (dept == DeptPkt)
        {
            if (d.Status == "PktPendingReceive")
                return "Tiếp nhận";
            if (d.Status == "PktReceived" && d.PktReceiverId == userId)
                return "Xác nhận PKT";
            return null;
        }

        return null;
    }

    /// <summary>Việc tiếp theo của PQLN với chứng từ nợ, theo đúng điều kiện trả chứng từ cho PDV ở tầng Application.</summary>
    static string GetPqlnDebtAction(DebtDocumentDto d)
    {
        var items = d.DebtItemPreviews ?? [];
        var fromSales = items.Where(x => x.TargetCode == DeptPqln && x.Tone != "success").ToList();
        if (fromSales.Any(x => x.Tone == "primary")) return "Xác nhận CT";
        if (fromSales.Count > 0) return WaitingActionPrefix + (d.OriginDepartmentCode ?? DeptPkh);
        return items.Any(x => x.SourceCode == DeptPqln && x.Tone is ("danger" or "rejected"))
            ? "Trả CT cho PDV"
            : WaitingActionPrefix + DeptPdv;
    }

    /// <summary>Phòng tạo hồ sơ: còn chứng từ chưa bổ sung thì bổ sung, đã bổ sung hết thì chờ phòng nhận xác nhận.</summary>
    static string GetSalesDebtAction(DebtDocumentDto d)
    {
        var open = (d.DebtItemPreviews ?? []).Where(x => x.SourceCode != DeptPqln && x.Tone != "success").ToList();
        if (open.Count == 0 || open.Any(x => x.Tone != "primary")) return "Bổ sung CT";
        return WaitingActionPrefix + (d.Status == "PkhPendingSup" ? "SUP duyệt" : JoinDepts(open.Select(x => DebtTargetLabel(x.TargetCode, d.WorkflowType))));
    }

    /// <summary>PDV sau bút toán: có chứng từ đã bổ sung thì xác nhận, chưa có thì chờ phòng còn nợ.</summary>
    static string GetPdvDebtAction(DebtDocumentDto d)
    {
        var open = (d.DebtItemPreviews ?? []).Where(x => x.TargetCode == DeptPdv && x.Tone != "success").ToList();
        if (open.Count == 0 || open.Any(x => x.Tone == "primary")) return "Xác nhận CT";
        return WaitingActionPrefix + JoinDepts(open.Select(x => DebtSourceLabel(x.SourceCode == DeptPkh ? d.OriginDepartmentCode ?? DeptPkh : x.SourceCode, d.WorkflowType)));
    }

    static string JoinDepts(IEnumerable<string> codes) => string.Join(", ", codes.Distinct().Order());

    const string WaitingActionPrefix = "Chờ ";

    /// <summary>Hồ sơ vẫn do người dùng phụ trách nhưng đang chờ phòng khác, chưa có gì để làm.</summary>
    public static bool IsWaitingForOtherDept(string? actionLabel)
        => actionLabel?.StartsWith(WaitingActionPrefix, StringComparison.Ordinal) == true;

    public static bool IsActionRequiredForUser(DebtDocumentDto d, Guid? userId, string? deptCode, string? role)
        => GetMyActionLabel(d, userId, deptCode, role) != null;

    public static bool IsActionRequiredForUser(DebtDocumentDto d, AppUserDto? user)
        => user != null && GetMyActionLabel(d, user.Id, user.DepartmentCode, user.Role) != null;
        public static bool IsWaitingToClaimAction(string? actionLabel)
        => actionLabel is "Tiếp nhận" or "Duyệt hồ sơ";

    public static bool IsWaitingToClaimForUser(DebtDocumentDto d, Guid? userId, string? deptCode, string? role)
        => IsWaitingToClaimAction(GetMyActionLabel(d, userId, deptCode, role));

    public static bool IsWaitingToClaimForUser(DebtDocumentDto d, AppUserDto? user)
        => user != null && IsWaitingToClaimForUser(d, user.Id, user.DepartmentCode, user.Role);

    public static bool IsMyInProgressForUser(DebtDocumentDto d, Guid? userId, string? deptCode, string? role)
    {
        var label = GetMyActionLabel(d, userId, deptCode, role);
        return label != null && !IsWaitingToClaimAction(label);
    }

    public static bool IsMyInProgressForUser(DebtDocumentDto d, AppUserDto? user)
        => user != null && IsMyInProgressForUser(d, user.Id, user.DepartmentCode, user.Role);

    public static string FormatDate(string? isoDate)
    {
        if (string.IsNullOrWhiteSpace(isoDate)) return "—";
        return DateOnly.TryParse(isoDate, out var d) ? d.ToString("dd/MM/yyyy") : isoDate;
    }

    public static string FormatVnTime(DateTime utc)
    {
        var vn = utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime().AddHours(7) : utc.AddHours(7);
        return vn.ToString("dd/MM HH:mm");
    }

    public static string FormatFullVnTime(DateTime utc)
    {
        var vn = utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime().AddHours(7) : utc.AddHours(7);
        return vn.ToString("dd/MM/yyyy HH:mm");
    }

    public static IEnumerable<int?> GetVisiblePages(int currentPage, int totalPages)
    {
        if (totalPages <= 7)
        {
            for (int i = 1; i <= totalPages; i++) yield return i;
            yield break;
        }

        yield return 1;
        if (currentPage > 3) yield return null;

        int start = Math.Max(2, currentPage - 1);
        int end = Math.Min(totalPages - 1, currentPage + 1);
        for (int i = start; i <= end; i++) yield return i;

        if (currentPage < totalPages - 2) yield return null;
        yield return totalPages;
    }
}

public record DeptOption(Guid Id, string Code, string Name)
{
    public DeptOption() : this(Guid.Empty, "", "") { }
    public string Label { get => Name; init => Name = value; }
}