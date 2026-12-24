namespace DebtManagement.Shared.Constants;

public static class WorkflowConstants
{
    // Luồng xử lý hồ sơ
    public const string WorkflowStandard = "pkh_pqln_pdv";
    public const string WorkflowDirectPdv = "pkh_pdv";
    public const string WorkflowPkhPqln = "pkh_pqln";

    // Tên lỗi KPI của PDV ở luồng PKH → PDV khi quá hạn mà chưa chọn lưu tại PDV / chuyển PKT
    public const string KpiLateStorageChoice = "Chậm xác nhận / chọn nơi lưu hồ sơ";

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