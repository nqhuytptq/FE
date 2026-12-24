namespace DebtManagement.Shared.Constants;

public static class WorkflowConstants
{
    // Luồng xử lý hồ sơ
    public const string WorkflowStandard = "pkh_pqln_pdv";
    public const string WorkflowDirectPdv = "pkh_pdv";
    public const string WorkflowPkhPqln = "pkh_pqln";
    // Nội bộ PGD tại quầy: các bước như PKH → PDV nhưng bộ phận Tác nghiệp của chính PGD đó tiếp nhận.
    // Các cột / trạng thái / mã đích "PDV" của hồ sơ luồng này được hiểu là bộ phận Tác nghiệp.
    public const string WorkflowPgdInternal = "pgd_noi_bo";

    public static bool IsPgdInternal(string? workflowType)
        => string.Equals(workflowType?.Trim(), WorkflowPgdInternal, StringComparison.OrdinalIgnoreCase);

    /// <summary>Luồng chỉ có một bên tiếp nhận, không qua PQLN, bên tiếp nhận chọn lưu tại chỗ hoặc chuyển PKT.</summary>
    public static bool IsDirectFlow(string? workflowType)
        => IsPgdInternal(workflowType)
           || string.Equals(workflowType?.Trim(), WorkflowDirectPdv, StringComparison.OrdinalIgnoreCase);

    // Tên bộ phận tiếp nhận hiển thị thay cho "PDV" ở luồng nội bộ PGD
    public const string CounterUnitName = "Tác nghiệp";
    // Tên bên nợ (cán bộ khách hàng tạo hồ sơ) ở luồng nội bộ PGD, vì hai bên cùng một phòng
    public const string CreditUnitName = "Tín dụng";

    // Tên lỗi KPI của PDV ở luồng PKH → PDV khi quá hạn mà chưa chọn lưu tại PDV / chuyển PKT
    public const string KpiLateStorageChoice = "Chậm xác nhận / chọn nơi lưu hồ sơ";

    // Lỗi của bộ phận Tác nghiệp ở luồng nội bộ PGD: cùng tính cho PGD nên phải ghi rõ bộ phận
    public const string KpiCounterPrefix = CounterUnitName + ": ";

    public static bool IsLateStorageChoice(string? kpiItemName)
        => kpiItemName is KpiLateStorageChoice or KpiCounterPrefix + KpiLateStorageChoice;

    // Đối tượng khách hàng
    public const string CustomerCompany = "company";
    public const string CustomerIndividual = "individual";

    // Mã phòng ban (nhóm luồng & phòng nghiệp vụ)
    public const string DeptPkh = "PKH";
    public const string DeptPqln = "PQLN";
    public const string DeptPdv = "PDV";
    public const string DeptPkt = "PKT";

    // Mã 4 phòng bán hàng thực tế
    public const string DeptKhdn = "KHDN";
    public const string DeptKhbl = "KHBL";
    public const string DeptPgdLlq = "PGD_LLQ";
    public const string DeptPgdCd = "PGD_CD";

    public static readonly string[] RealSalesDepartmentCodes =
    [
        DeptKhdn,
        DeptKhbl,
        DeptPgdLlq,
        DeptPgdCd
    ];

    public static readonly HashSet<string> SalesDepartmentCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        DeptKhdn,
        DeptKhbl,
        DeptPgdLlq,
        DeptPgdCd,
        DeptPkh // Giữ lại PKH để tương thích dữ liệu lịch sử
    };

    public static bool IsSalesDept(string? deptCode)
        => !string.IsNullOrWhiteSpace(deptCode) && SalesDepartmentCodes.Contains(deptCode.Trim());

    public static bool IsPgdDept(string? deptCode)
        => deptCode?.Trim().ToUpperInvariant() is DeptPgdLlq or DeptPgdCd;

    /// <summary>Cán bộ tác nghiệp tại quầy của PGD: tiếp nhận hồ sơ nội bộ, không tạo hồ sơ.</summary>
    public static bool IsPgdCounter(string? role, string? deptCode)
        => string.Equals(role?.Trim(), RolePgdCounter, StringComparison.OrdinalIgnoreCase) && IsPgdDept(deptCode);

    public static bool IsPktDept(string? deptCode)
        => string.Equals(deptCode?.Trim(), DeptPkt, StringComparison.OrdinalIgnoreCase);

    public static bool IsGlobalViewer(string? role, string? deptCode)
        => string.Equals(role?.Trim(), RoleAdmin, StringComparison.OrdinalIgnoreCase)
           || IsPktDept(deptCode);

    public static string GetWorkflowGroup(string? deptCode)
        => IsSalesDept(deptCode) ? DeptPkh : (deptCode?.Trim().ToUpperInvariant() ?? "");

    public static string GetDepartmentDisplayName(string? deptCode) => (deptCode?.Trim().ToUpperInvariant()) switch
    {
        DeptKhdn => "Khách hàng Doanh nghiệp",
        DeptKhbl => "Khách hàng Bán lẻ",
        DeptPgdLlq => "PGD Lạc Long Quân",
        DeptPgdCd => "PGD Cửa Đông",
        DeptPkh => "Phòng Khách hàng (Cũ)",
        DeptPqln => "Phòng Quản lý nợ",
        DeptPdv => "Phòng Dịch vụ khách hàng",
        DeptPkt => "Phòng Kế toán",
        _ => deptCode ?? "—"
    };

    // Vai trò người dùng
    public const string RoleAdmin = "admin";
    public const string RoleManager = "manager";
    public const string RoleStaff = "staff";
    public const string RolePgdCounter = "pgd_counter"; // Cán bộ tác nghiệp (PGD)

    // Tên trạng thái hồ sơ (khớp enum DocumentStatus)
    public static class StatusNames
    {
        public const string PkhPendingSup = "PkhPendingSup";
        public const string PqlnPendingReceive = "PqlnPendingReceive";
        public const string PqlnReceived = "PqlnReceived";
        public const string PqlnPendingSup = "PqlnPendingSup";
        public const string PqlnApproved = "PqlnApproved";
        public const string PdvPendingReceive = "PdvPendingReceive";
        public const string PdvReceived = "PdvReceived";
        public const string PdvEntryPosted = "PdvEntryPosted";
        public const string PdvEntryApproved = "PdvEntryApproved";
        public const string Completed = "Completed";
        public const string ReturnedToPkh = "ReturnedToPkh";
        public const string ReturnedToPqln = "ReturnedToPqln";
        public const string PdvPendingTransferPkt = "PdvPendingTransferPkt";
        public const string PktPendingReceive = "PktPendingReceive";
        public const string PktRejected = "PktRejected";
        public const string PktReceived = "PktReceived";
        
    }
}