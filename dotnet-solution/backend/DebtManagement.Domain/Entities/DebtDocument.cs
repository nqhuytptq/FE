namespace DebtManagement.Domain.Entities;

public enum DocumentStatus
{
    Draft,                  // Khởi tạo
    PkhPendingSup,          // Chờ SUP PKH duyệt
    PqlnPendingReceive,     // Chờ PQLN tiếp nhận
    PqlnReceived,           // PQLN đã tiếp nhận
    PqlnPendingSup,         // Chờ SUP PQLN duyệt
    PqlnApproved,           // SUP PQLN đã duyệt (Chờ bổ sung đủ chứng từ nợ - Luồng PKH_PQLN)
    PdvPendingReceive,      // Chờ PDV tiếp nhận
    PdvReceived,            // PDV đã tiếp nhận
    PdvEntryPosted,         // Đã đi bút toán (Chờ SUP PDV duyệt)
    PdvEntryApproved,       // SUP PDV đã duyệt bút toán (Chờ bổ sung đủ chứng từ nợ - Luồng 1)
    Completed,              // ĐÃ HOÀN TẤT
    Rejected,               // Từ chối
    ReturnedToPkh,          // Hồ sơ bị trả lại phòng PKH
    ReturnedToPqln,          // Hồ sơ bị trả lại phòng PQLN
    PdvPendingTransferPkt,  // Đủ CT nợ, chờ cán bộ cuối của PDV chuyển sang PKT
    PktPendingReceive,      // Đã chuyển sang PKT, chờ nhân viên PKT tiếp nhận
    PktReceived,            // Nhân viên PKT đã tiếp nhận, đang kiểm tra bộ hồ sơ
    PktRejected,            // PKT từ chối nhận bộ hồ sơ, trả về PDV
}

public enum CustomerType
{
    Company,
    Individual
}

public enum DocumentPriority
{
    Low,
    Normal,
    High,
    Urgent
}

public class DebtDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string DocumentNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? CustomerCif { get; set; }
    public string CustomerType { get; set; } = "company"; // "company" | "individual"
    public string WorkflowType { get; set; } = "pkh_pqln_pdv"; // "pkh_pqln_pdv" | "pkh_pdv" | "pkh_pqln"
    public DateOnly IssueDate { get; set; }
    public Guid? CurrentDepartmentId { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.PkhPendingSup;
    public DocumentPriority Priority { get; set; } = DocumentPriority.Normal;
    public string? Notes { get; set; }

    // --- Chứng từ nợ ---
    public bool HasDebtDocuments { get; set; } = false; // Có chứng từ nợ không?

    // --- Audit & Tracking luồng ---
    public Guid? CreatedByUserId { get; set; }          // NV PKH khởi tạo
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? SupPkhApprovedAt { get; set; }     // Thời gian duyệt SUP PKH
    public Guid? SupPkhApproverId { get; set; }

    public Guid? PqlnReceiverId { get; set; }           // Cán bộ PQLN tiếp nhận
    public DateTime? PqlnReceivedAt { get; set; }       // Thời gian tiếp nhận PQLN
    public DateTime? SupPqlnApprovedAt { get; set; }    // Thời gian duyệt SUP PQLN
    public Guid? SupPqlnApproverId { get; set; }
    public DateTime? PqlnApprovedAt { get; set; }       // Mốc PQLN bấm hoàn tất xử lý (T0 cho luồng pkh_pqln)

    public Guid? PdvReceiverId { get; set; }            // Cán bộ PDV tiếp nhận
    public DateTime? PdvReceivedAt { get; set; }        // Thời gian tiếp nhận PDV
    public DateTime? EntryPostedAt { get; set; }        // Thời gian đi bút toán
    public Guid? EntryPostedById { get; set; }

    public DateTime? SupPdvApprovedEntryAt { get; set; } // SUP PDV duyệt lần 1 (Bút toán)
    public Guid? SupPdvEntryApproverId { get; set; }

    public DateTime? CompletedAt { get; set; }          // Hoàn thành hồ sơ
    public Guid? CompletedByUserId { get; set; }
    // --- Bàn giao hồ sơ PDV -> PKT (Luồng tiêu chuẩn) ---
    public Guid? PdvFinalVerifierId { get; set; }       // Cán bộ cuối cùng của PDV xác nhận đủ CT / đi bút toán
    public DateTime? PktTransferredAt { get; set; }     // Thời điểm PDV chuyển hồ sơ sang PKT
    public Guid? PktTransferredById { get; set; }
    public DateTime? PktConfirmedAt { get; set; }       // Thời điểm PKT xác nhận đã nhận đủ bộ hồ sơ
    public Guid? PktConfirmedById { get; set; }
    public string? PktRejectReason { get; set; }        // Lý do PKT từ chối nhận
    public DateTime? PktRejectedAt { get; set; }
    public Guid? PktRejectedById { get; set; }
    public string? PktRejectedByName { get; set; }
    public Guid? PktReceiverId { get; set; }            // Nhân viên PKT tiếp nhận bộ hồ sơ
    public DateTime? PktReceivedAt { get; set; }        // Thời điểm nhân viên PKT tiếp nhận
    public AppUser? PktReceiver { get; set; }

    public AppUser? PdvFinalVerifier { get; set; }

    // --- Thông tin trả lại hiện hành ---
    public string? ReturnReason { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public Guid? ReturnedByUserId { get; set; }
    public string? ReturnedByUserName { get; set; }
    public string? ReturnedFromDepartmentCode { get; set; }

    // --- Navigation ---
    public Department? CurrentDepartment { get; set; }
    public AppUser? CreatedByUser { get; set; }
    public AppUser? PqlnReceiver { get; set; }
    public AppUser? PdvReceiver { get; set; }
    public ICollection<DebtItem> DebtItems { get; set; } = [];
    public ICollection<CirculationHistory> History { get; set; } = [];
    public ICollection<DocumentEditLog> EditLogs { get; set; } = [];
}