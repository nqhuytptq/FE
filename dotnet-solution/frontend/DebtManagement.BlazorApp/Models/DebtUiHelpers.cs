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
        _ => string.IsNullOrWhiteSpace(role) ? "—" : role
    };

    public static string WorkflowBadgeText(string? workflowType) => workflowType switch
    {
        WorkflowDirectPdv => "Chuyển thẳng PDV",
        WorkflowPkhPqln => "Luồng PKH → PQLN",
        _ => "Tiêu chuẩn"
    };

    public static bool CanSeePktWorkflow(string? deptCode, string? role = null)
    {
        if (string.IsNullOrWhiteSpace(deptCode) && string.IsNullOrWhiteSpace(role))
            return true;

        if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
            return true;

        return string.Equals(deptCode, DeptPdv, StringComparison.OrdinalIgnoreCase)
            || string.Equals(deptCode, DeptPkt, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPktTransitionStatus(string? status) =>
        status is "PdvPendingTransferPkt" or "PktPendingReceive" or "PktReceived" or "PktRejected";

    public static string EffectiveStatusForViewer(string status, string? deptCode, string? role = null) =>
        !CanSeePktWorkflow(deptCode, role) && IsPktTransitionStatus(status)
            ? "Completed"
            : status;

    public static string StatusLabel(string status, string? deptCode = null, string? role = null)
    {
        var eff = EffectiveStatusForViewer(status, deptCode, role);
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

    public static string StatusPillClass(string status, string? deptCode = null, string? role = null)
    {
        var eff = EffectiveStatusForViewer(status, deptCode, role);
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
        var eff = EffectiveStatusForViewer(d.Status, deptCode, role);
        return eff switch
        {
            "PkhPendingSup" => $"SUP {d.OriginDepartmentCode ?? DeptPkh}",
            "ReturnedToPkh" => d.CreatedByUserName ?? "—",
            "PqlnPendingReceive" => "Chờ PQLN nhận",
            "PqlnReceived" or "ReturnedToPqln" or "PqlnApproved" => d.PqlnReceiverName ?? "—",
            "PqlnPendingSup" => "SUP PQLN",
            "PdvPendingReceive" => "Chờ PDV nhận",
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

        if (role != RoleStaff)
            return null;

        if (IsSalesDept(dept) && d.CreatedByUserId == userId)
        {
            if (d.Status == "ReturnedToPkh")
                return "Gửi lại SUP";
            if (d.TotalDebtItems > d.SupplementedDebtItems)
                return "Bổ sung CT";
            return null;
        }

        if (dept == DeptPqln && wf != WorkflowDirectPdv)
        {
            if (d.Status == "PqlnPendingReceive")
                return "Tiếp nhận";
            if (d.PqlnReceiverId == userId)
            {
                if (d.Status is "PqlnReceived" or "ReturnedToPqln")
                    return wf == WorkflowPkhPqln ? "Hoàn tất PQLN" : "Xử lý & chuyển";
                if (d.TotalDebtItems > d.SupplementedDebtItems)
                    return "Bổ sung / XN CT";
            }
            return null;
        }

        if (dept == DeptPdv && wf != WorkflowPkhPqln)
        {
            if (d.Status == "PdvPendingReceive")
                return "Tiếp nhận";

            var finalVerifier = d.PdvFinalVerifierId ?? d.PdvReceiverId;
            if (finalVerifier == userId)
            {
                if (d.Status == "PdvPendingTransferPkt")
                    return "Chuyển PKT";
                if (d.Status == "PktRejected")
                    return "Chuyển lại PKT";
            }

            if (d.PdvReceiverId == userId)
            {
                if (d.Status == "PdvReceived")
                    return "Đi bút toán";
                if (d.TotalDebtItems > d.SupplementedDebtItems)
                    return "Xác nhận CT";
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