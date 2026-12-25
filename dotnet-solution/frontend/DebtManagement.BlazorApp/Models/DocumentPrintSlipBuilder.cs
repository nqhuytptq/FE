using System.Net;
using System.Text;
using DebtManagement.Shared.DTOs;
using static DebtManagement.BlazorApp.Models.DebtUiHelpers;
using static DebtManagement.Shared.Constants.WorkflowConstants;

namespace DebtManagement.BlazorApp.Models;

public static class DocumentPrintSlipBuilder
{
    public static string BuildSuggestedFileName(DebtDocumentDetailDto doc)
    {
        var raw = $"Phieu_{doc.DocumentNumber}";
        foreach (var ch in System.IO.Path.GetInvalidFileNameChars())
        {
            raw = raw.Replace(ch, '_');
        }
        return raw;
    }

    public static string BuildHtml(
        DebtDocumentDetailDto doc,
        string? viewerDeptCode,
        string? viewerRole,
        string? printedByName)
    {
        var originCode = string.IsNullOrWhiteSpace(doc.OriginDepartmentCode)
            ? DeptPkh
            : doc.OriginDepartmentCode.Trim();
        var isDirectPdv = IsDirectFlow(doc.WorkflowType);
        var isPgdInternal = IsPgdInternal(doc.WorkflowType);
        var isPkhPqln = doc.WorkflowType == WorkflowPkhPqln;
        var canViewPktSteps = CanSeePktWorkflow(viewerDeptCode, viewerRole, doc.WorkflowType);
        var st = doc.Status ?? string.Empty;
        var displayDeptName = (!canViewPktSteps && (IsPktTransitionStatus(st) || doc.CurrentDepartmentCode == DeptPkt))
            ? (isPgdInternal ? doc.OriginDepartmentName ?? originCode : "Phòng Dịch vụ khách hàng")
            : (doc.CurrentDepartmentName ?? "—");
        var statusText = DocumentStatusLabel(st, doc.WorkflowType, doc.PktConfirmedAt, doc.PdvFinalVerifierId, doc.PktTransferEnabled, viewerDeptCode, viewerRole);

        var pkhItems = doc.DebtItems
            .Where(x => IsSalesDept(x.SourceDepartmentCode ?? originCode))
            .ToList();
        var pqlnItems = doc.DebtItems
            .Where(x => string.Equals(x.SourceDepartmentCode, DeptPqln, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var totalItems = doc.DebtItems.Count;
        var completedItems = doc.DebtItems.Count(x => IsItemDone(x, doc.WorkflowType));
        var totalPct = totalItems == 0 ? 100 : (int)Math.Round(100.0 * completedItems / totalItems);

        var workflowFullText = isPgdInternal
            ? $"Nội bộ PGD tại quầy ({originCode})"
            : isDirectPdv
            ? $"Chuyển thẳng PDV ({originCode} → PDV)"
            : (isPkhPqln
                ? $"Chuyển PQLN xử lý ({originCode} → PQLN)"
                : $"Tiêu chuẩn ({originCode} → PQLN → PDV)");

        var customerTypeText = doc.CustomerType == "individual"
            ? "Khách hàng Cá nhân"
            : "Khách hàng Công ty";

        var printedAt = FormatFullVnTime(DateTime.UtcNow);
        var suggestedTitle = BuildSuggestedFileName(doc);

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"vi\">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset=\"utf-8\" />");
        sb.AppendLine($"<title>{Enc(suggestedTitle)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine(@"
            @page {
                size: A4 portrait;
                margin: 9mm 13mm;
            }
            * {
                box-sizing: border-box;
                -webkit-print-color-adjust: exact !important;
                print-color-adjust: exact !important;
            }
            body {
                font-family: 'Segoe UI', Arial, Helvetica, sans-serif;
                font-size: 11.5px;
                line-height: 1.45;
                color: #111827;
                background: #ffffff;
                margin: 0;
                padding: 0;
            }
            .slip-top {
                display: flex;
                justify-content: space-between;
                align-items: flex-start;
                gap: 12px;
                padding-bottom: 10px;
                border-bottom: 2px solid #006837;
            }
            .brand-box {
                display: flex;
                align-items: center;
                gap: 10px;
            }
            .brand-logo {
                height: 30px;
                width: auto;
                object-fit: contain;
            }
            .brand-name {
                font-size: 12.5px;
                font-weight: 700;
                color: #006837;
                letter-spacing: 0.2px;
            }
            .brand-sub {
                font-size: 10.5px;
                color: #4b5563;
            }
            .print-meta {
                text-align: right;
                font-size: 10.5px;
                color: #4b5563;
                white-space: nowrap;
            }
            .hero-bar {
                background: #006837;
                color: #ffffff;
                border-radius: 8px;
                padding: 12px 16px;
                margin-top: 10px;
            }
            .hero-title {
                font-size: 11px;
                letter-spacing: 0.6px;
                text-transform: uppercase;
                opacity: 0.9;
                margin-bottom: 4px;
            }
            .hero-doc {
                font-family: Consolas, 'Courier New', monospace;
                font-size: 12px;
                opacity: 0.95;
            }
            .hero-customer {
                font-size: 19px;
                font-weight: 700;
                margin: 3px 0 8px 0;
                line-height: 1.2;
            }
            .hero-badges {
                display: flex;
                flex-wrap: wrap;
                gap: 6px;
            }
            .h-badge {
                display: inline-block;
                padding: 2px 9px;
                border-radius: 999px;
                font-size: 10.5px;
                font-weight: 600;
                background: rgba(255, 255, 255, 0.2);
                color: #ffffff;
            }
            .h-badge-status {
                background: #ffffff;
                color: #006837;
            }
            .alert-box {
                margin-top: 10px;
                padding: 8px 12px;
                border-radius: 6px;
                border: 1px solid #f5b4b4;
                background: #fef2f2;
                color: #991b1b;
                font-size: 11px;
                break-inside: avoid;
                page-break-inside: avoid;
            }
            .section {
                margin-top: 12px;
                border: 1px solid #d1d5db;
                border-radius: 8px;
                overflow: hidden;
            }
            .section-head {
                display: flex;
                justify-content: space-between;
                align-items: center;
                padding: 7px 12px;
                background: #f3f6f4;
                border-bottom: 1px solid #d1d5db;
                font-size: 12px;
                font-weight: 700;
                color: #064e3b;
            }
            .section-head-sub {
                font-size: 11px;
                font-weight: 600;
                color: #4b5563;
            }
            .info-table {
                width: 100%;
                border-collapse: collapse;
            }
            .info-table td {
                width: 50%;
                padding: 4px 12px;
                border-bottom: 1px solid #eef2f0;
                vertical-align: top;
                font-size: 11.5px;
            }
            .info-table tr:last-child td {
                border-bottom: none;
            }
            .info-lbl {
                color: #4b5563;
            }
            .progress-track {
                height: 5px;
                background: #e5e7eb;
                width: 100%;
            }
            .progress-fill {
                height: 100%;
                background: #0a7a42;
            }
            .group-title {
                display: flex;
                justify-content: space-between;
                align-items: center;
                padding: 5px 12px;
                background: #fafafa;
                border-bottom: 1px solid #e5e7eb;
                font-size: 10.5px;
                font-weight: 700;
                color: #4b5563;
                text-transform: uppercase;
                letter-spacing: 0.3px;
            }
            .data-table {
                width: 100%;
                border-collapse: collapse;
            }
            .data-table thead th {
                text-align: left;
                padding: 6px 10px;
                font-size: 10.5px;
                font-weight: 700;
                color: #374151;
                background: #f9fafb;
                border-bottom: 1px solid #d1d5db;
            }
            .data-table tbody td {
                padding: 6px 10px;
                border-bottom: 1px solid #eef0f2;
                vertical-align: top;
                font-size: 11px;
            }
            .data-table tbody tr:last-child td {
                border-bottom: none;
            }
            .data-table tr {
                break-inside: avoid;
                page-break-inside: avoid;
            }
            .text-center { text-align: center !important; }
            .mono { font-family: Consolas, 'Courier New', monospace; }
            .muted { color: #6b7280; }
            .danger { color: #b91c1c; }
            .success { color: #047857; }
            .primary { color: #1d4ed8; }
            .pill {
                display: inline-block;
                padding: 2px 7px;
                border-radius: 999px;
                font-size: 10px;
                font-weight: 600;
                white-space: nowrap;
                border: 1px solid transparent;
            }
            .pill-amber { background: #fef3c7; color: #92400e; border-color: #fcd34d; }
            .pill-blue { background: #dbeafe; color: #1e40af; border-color: #93c5fd; }
            .pill-green { background: #d1fae5; color: #065f46; border-color: #6ee7b7; }
            .pill-red { background: #fee2e2; color: #991b1b; border-color: #fca5a5; }
            .pill-target-pdv { background: #e0f2fe; color: #0369a1; border-color: #bae6fd; }
            .pill-target-pqln { background: #fef9c3; color: #854d0e; border-color: #fde047; }
            .hidden-note {
                margin: 8px 12px;
                padding: 6px 10px;
                border-radius: 6px;
                background: #f1f5f9;
                border: 1px solid #cbd5e1;
                font-size: 10.5px;
                color: #334155;
            }
            .empty-row {
                padding: 8px 12px;
                color: #6b7280;
                font-style: italic;
                font-size: 11px;
            }
            .sign-table {
                width: 100%;
                margin-top: 12px;
                border-collapse: collapse;
                table-layout: fixed;
                break-inside: avoid;
                page-break-inside: avoid;
            }
            .sign-table th,
            .sign-table td {
                border: 1px solid #111827;
                padding: 4px 10px;
                text-align: left;
                vertical-align: top;
                font-size: 11.5px;
            }
            .sign-table th {
                background: #f3f6f4;
                font-weight: 700;
            }
            .sig-title {
                font-weight: 700;
            }
            .sig-sub {
                font-weight: 700;
                font-style: italic;
            }
            .sig-space {
                height: 48px;
            }
            .sig-line {
                min-height: 17px;
            }
            .slip-footer {
                margin-top: 14px;
                padding-top: 6px;
                border-top: 1px dashed #d1d5db;
                font-size: 9.5px;
                color: #6b7280;
                display: flex;
                justify-content: space-between;
            }
        ");
        sb.AppendLine("</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");

        // 1. Đầu phiếu
        sb.AppendLine("<div class=\"slip-top\">");
        sb.AppendLine("  <div class=\"brand-box\">");
        sb.AppendLine("    <img src=\"images/Logo-Vietcombank-Sl.webp\" alt=\"Vietcombank\" class=\"brand-logo\" onerror=\"this.style.display='none'\" />");
        sb.AppendLine("    <div>");
        sb.AppendLine("      <div class=\"brand-name\">NGÂN HÀNG TMCP NGOẠI THƯƠNG VIỆT NAM</div>");
        sb.AppendLine("      <div class=\"brand-sub\">Chi nhánh Tây Hồ · Hệ thống quản lý hồ sơ văn bản nợ</div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </div>");
        sb.AppendLine("  <div class=\"print-meta\">");
        sb.AppendLine($"    <div>Ngày in: <b>{Enc(printedAt)}</b></div>");
        if (!string.IsNullOrWhiteSpace(printedByName))
        {
            sb.AppendLine($"    <div>Người in: <b>{Enc(printedByName)}</b></div>");
        }
        sb.AppendLine("  </div>");
        sb.AppendLine("</div>");

        // 2. Thanh tiêu đề hồ sơ
        sb.AppendLine("<div class=\"hero-bar\">");
        sb.AppendLine("  <div class=\"hero-title\">Phiếu theo dõi hồ sơ văn bản nợ</div>");
        sb.AppendLine("  <div class=\"hero-doc\">" + Enc(doc.DocumentNumber)
            + (string.IsNullOrWhiteSpace(doc.CustomerCif) ? string.Empty : " · CIF: " + Enc(doc.CustomerCif))
            + "</div>");
        sb.AppendLine($"  <div class=\"hero-customer\">{Enc(doc.CustomerName)}</div>");
        sb.AppendLine("  <div class=\"hero-badges\">");
        sb.AppendLine($"    <span class=\"h-badge\">{(doc.CustomerType == "individual" ? "Cá nhân" : "Công ty")}</span>");
        sb.AppendLine($"    <span class=\"h-badge\">{Enc(WorkflowBadgeText(doc.WorkflowType))}</span>");
        sb.AppendLine($"    <span class=\"h-badge\">{Enc(displayDeptName)}</span>");
        sb.AppendLine($"    <span class=\"h-badge h-badge-status\">{Enc(statusText)}</span>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</div>");

        // 3. Cảnh báo trả lại / từ chối (nếu có)
        if (st is "ReturnedToPkh" or "ReturnedToPqln" && !string.IsNullOrWhiteSpace(doc.ReturnReason))
        {
            var retTime = doc.ReturnedAt.HasValue ? $" ({Enc(FormatFullVnTime(doc.ReturnedAt.Value))})" : string.Empty;
            sb.AppendLine("<div class=\"alert-box\">");
            sb.AppendLine($"  <div><b>Hồ sơ đã bị trả lại từ {Enc(doc.ReturnedFromDepartmentCode ?? "—")} bởi {Enc(doc.ReturnedByUserName ?? "—")}</b>{retTime}</div>");
            sb.AppendLine($"  <div>Lý do: <b>{Enc(doc.ReturnReason)}</b></div>");
            sb.AppendLine("</div>");
        }
        if (canViewPktSteps && st == "PktRejected" && !string.IsNullOrWhiteSpace(doc.PktRejectReason))
        {
            var rejTime = doc.PktRejectedAt.HasValue ? $" ({Enc(FormatFullVnTime(doc.PktRejectedAt.Value))})" : string.Empty;
            sb.AppendLine("<div class=\"alert-box\">");
            sb.AppendLine($"  <div><b>PKT từ chối nhận bộ hồ sơ bởi {Enc(doc.PktRejectedByName ?? "—")}</b>{rejTime}</div>");
            sb.AppendLine($"  <div>Lý do: <b>{Enc(doc.PktRejectReason)}</b></div>");
            sb.AppendLine("</div>");
        }

        // 4. Thông tin chung hồ sơ
        sb.AppendLine("<div class=\"section\">");
        sb.AppendLine("  <div class=\"section-head\"><span>Thông tin chung hồ sơ</span></div>");
        sb.AppendLine("  <table class=\"info-table\">");
        sb.AppendLine("    <tr>");
        sb.AppendLine($"      <td><span class=\"info-lbl\">Mã CIF:</span> <b>{Enc(string.IsNullOrWhiteSpace(doc.CustomerCif) ? "—" : doc.CustomerCif)}</b></td>");
        sb.AppendLine($"      <td><span class=\"info-lbl\">Đối tượng:</span> <b>{Enc(customerTypeText)}</b></td>");
        sb.AppendLine("    </tr>");
        sb.AppendLine("    <tr>");
        sb.AppendLine($"      <td><span class=\"info-lbl\">Luồng xử lý:</span> <b>{Enc(workflowFullText)}</b></td>");
        sb.AppendLine($"      <td><span class=\"info-lbl\">Ngày phát sinh:</span> <b>{Enc(FormatDate(doc.IssueDate))}</b></td>");
        sb.AppendLine("    </tr>");
        sb.AppendLine("    <tr>");
        sb.AppendLine($"      <td><span class=\"info-lbl\">Đơn vị khởi tạo:</span> <b>{Enc(originCode)} — {Enc(doc.CreatedByUserName ?? "—")}</b></td>");
        sb.AppendLine($"      <td><span class=\"info-lbl\">Độ ưu tiên:</span> <b>{Enc(PriorityLabel(doc.Priority))}</b></td>");
        sb.AppendLine("    </tr>");

        var handlerCells = new List<string>();
        if (!isDirectPdv)
        {
            handlerCells.Add($"<span class=\"info-lbl\">PQLN xử lý:</span> <b>{Enc(doc.PqlnReceiverName ?? "Chưa nhận")}</b>");
        }
        if (!isPkhPqln)
        {
            handlerCells.Add($"<span class=\"info-lbl\">{(isPgdInternal ? CounterUnitName : DeptPdv)} xử lý:</span> <b>{Enc(doc.PdvReceiverName ?? "Chưa nhận")}</b>");
        }
        if (canViewPktSteps && !isPkhPqln
            && (st is "PktPendingReceive" or "PktReceived" or "PktRejected" || doc.PktReceiverId != null))
        {
            handlerCells.Add($"<span class=\"info-lbl\">PKT xử lý:</span> <b>{Enc(doc.PktReceiverName ?? "Chưa nhận")}</b>");
        }

        for (var i = 0; i < handlerCells.Count; i += 2)
        {
            sb.AppendLine("    <tr>");
            sb.AppendLine($"      <td>{handlerCells[i]}</td>");
            sb.AppendLine($"      <td>{(i + 1 < handlerCells.Count ? handlerCells[i + 1] : string.Empty)}</td>");
            sb.AppendLine("    </tr>");
        }

        if (!string.IsNullOrWhiteSpace(doc.Notes))
        {
            sb.AppendLine("    <tr>");
            sb.AppendLine($"      <td colspan=\"2\"><span class=\"info-lbl\">Ghi chú hồ sơ:</span> {Enc(doc.Notes)}</td>");
            sb.AppendLine("    </tr>");
        }
        sb.AppendLine("  </table>");
        sb.AppendLine("</div>");

        // 5. Chứng từ nợ
        var debtSummaryText = doc.DebtItems.Count == 0 && doc.HiddenDebtItemsCount == 0
            ? "Không có"
            : (doc.DebtItems.Count == 0
                ? $"{doc.HiddenDebtItemsCount} chứng từ đã ẩn"
                : $"{completedItems}/{totalItems} chứng từ đã đủ");

        sb.AppendLine("<div class=\"section\">");
        sb.AppendLine($"  <div class=\"section-head\"><span>Chứng từ nợ</span><span class=\"section-head-sub\">{Enc(debtSummaryText)}</span></div>");
        sb.AppendLine($"  <div class=\"progress-track\"><div class=\"progress-fill\" style=\"width: {totalPct}%;\"></div></div>");

        if (doc.HiddenDebtItemsCount > 0)
        {
            sb.AppendLine($"  <div class=\"hidden-note\">Có <b>{doc.HiddenDebtItemsCount}</b> chứng từ nợ thuộc phạm vi theo dõi riêng của phòng ban khác (đã ẩn).</div>");
        }

        AppendDebtGroup(sb, pkhItems, originCode, originCode, doc.WorkflowType);
        if (!isDirectPdv && !isPkhPqln)
        {
            AppendDebtGroup(sb, pqlnItems, DeptPqln, originCode, doc.WorkflowType);
        }
        sb.AppendLine("</div>");

        // 6. Khung ký giao nhận: 4 vùng ký theo mẫu biên bản bàn giao
        AppendSignatureTable(sb, doc, originCode);

        // 7. Chân phiếu
        sb.AppendLine("<div class=\"slip-footer\">");
        sb.AppendLine($"  <span>Mã hồ sơ: {Enc(doc.DocumentNumber)}</span>");
        sb.AppendLine($"  <span>Xuất từ hệ thống Debt Management · {Enc(printedAt)}</span>");
        sb.AppendLine("</div>");

        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    static void AppendDebtGroup(
        StringBuilder sb,
        List<DebtItemDto> items,
        string groupDeptCode,
        string originCode,
        string workflowType)
    {
        var doneCount = items.Count(x => IsItemDone(x, workflowType));
        sb.AppendLine($"  <div class=\"group-title\"><span>Chứng từ {Enc(DebtSourceLabel(groupDeptCode, workflowType))}</span><span>{doneCount}/{items.Count}</span></div>");

        if (items.Count == 0)
        {
            sb.AppendLine($"  <div class=\"empty-row\">Không có chứng từ nợ {Enc(groupDeptCode)} hiển thị.</div>");
            return;
        }

        sb.AppendLine("  <table class=\"data-table\">");
        sb.AppendLine("    <thead>");
        sb.AppendLine("      <tr>");
        sb.AppendLine("        <th class=\"text-center\" style=\"width: 34px;\">STT</th>");
        sb.AppendLine("        <th>Tên chứng từ nợ</th>");
        sb.AppendLine("        <th class=\"text-center\" style=\"width: 48px;\">SL</th>");
        sb.AppendLine("        <th class=\"text-center\" style=\"width: 78px;\">Nợ phòng</th>");
        sb.AppendLine("        <th class=\"text-center\" style=\"width: 96px;\">Trạng thái</th>");
        sb.AppendLine("        <th style=\"width: 270px;\">Mốc thời gian</th>");
        sb.AppendLine("      </tr>");
        sb.AppendLine("    </thead>");
        sb.AppendLine("    <tbody>");

        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var targetCode = GetItemTargetCode(it, workflowType);
            var targetLabel = DebtTargetLabel(targetCode, workflowType);
            var isVerified = targetCode == DeptPdv ? it.IsVerifiedByPdv : it.IsVerifiedByPqln;
            var verifiedAt = targetCode == DeptPdv ? it.PdvVerifiedAt : it.PqlnVerifiedAt;
            var verifiedBy = targetCode == DeptPdv ? it.PdvVerifiedByUserName : it.PqlnVerifiedByUserName;
            var isRejected = !it.IsSupplemented && !string.IsNullOrWhiteSpace(it.LastRejectReason);
            var sourceCode = DebtSourceLabel(string.IsNullOrWhiteSpace(it.SourceDepartmentCode) ? groupDeptCode : it.SourceDepartmentCode, workflowType);

            string statusPill;
            if (isRejected)
                statusPill = "<span class=\"pill pill-red\">Bị từ chối</span>";
            else if (!it.IsSupplemented)
                statusPill = "<span class=\"pill pill-amber\">Chưa bổ sung</span>";
            else if (!isVerified)
                statusPill = $"<span class=\"pill pill-blue\">Chờ {Enc(targetLabel)} XN</span>";
            else
                statusPill = "<span class=\"pill pill-green\">Đã bổ sung</span>";

            var targetPillClass = targetCode == DeptPdv ? "pill-target-pdv" : "pill-target-pqln";

            sb.AppendLine("      <tr>");
            sb.AppendLine($"        <td class=\"text-center muted\">{i + 1}</td>");
            sb.AppendLine("        <td>");
            sb.AppendLine($"          <div><b>{Enc(it.ItemName)}</b></div>");
            if (!string.IsNullOrWhiteSpace(it.Notes))
            {
                sb.AppendLine($"          <div class=\"muted\" style=\"font-size: 10px;\">Ghi chú: {Enc(it.Notes)}</div>");
            }
            if (isRejected)
            {
                var rejTime = it.RejectedAt.HasValue ? $" · {Enc(FormatFullVnTime(it.RejectedAt.Value))}" : string.Empty;
                sb.AppendLine($"          <div class=\"danger\" style=\"font-size: 10px;\">Từ chối bởi {Enc(IsPgdInternal(workflowType) ? CounterUnitName : it.RejectedByDepartmentCode ?? "—")} ({Enc(it.RejectedByUserName ?? "—")}): <b>{Enc(it.LastRejectReason)}</b>{rejTime}</div>");
            }
            sb.AppendLine("        </td>");
            sb.AppendLine($"        <td class=\"text-center\"><b>{Math.Max(1, it.Quantity)}</b></td>");
            sb.AppendLine($"        <td class=\"text-center\"><span class=\"pill {targetPillClass}\">Nợ {Enc(targetLabel)}</span></td>");
            sb.AppendLine($"        <td class=\"text-center\">{statusPill}</td>");
            sb.AppendLine("        <td style=\"font-size: 10.2px;\">");
            if (it.CreatedAt != default)
            {
                sb.AppendLine($"          <div>{Enc(sourceCode)} tạo: <b>{Enc(FormatFullVnTime(it.CreatedAt))}</b></div>");
            }
            if (it.IsSupplemented)
            {
                var suppDept = string.Equals(groupDeptCode, DeptPqln, StringComparison.OrdinalIgnoreCase) ? DeptPqln : DebtSourceLabel(originCode, workflowType);
                var suppTime = it.SupplementedAt.HasValue ? FormatFullVnTime(it.SupplementedAt.Value) : "—";
                var suppBy = string.IsNullOrWhiteSpace(it.SupplementedByUserName) ? string.Empty : $" ({Enc(it.SupplementedByUserName)})";
                sb.AppendLine($"          <div>{Enc(suppDept)} bổ sung: <b>{Enc(suppTime)}</b>{suppBy}</div>");
                if (isVerified)
                {
                    var verTime = verifiedAt.HasValue ? FormatFullVnTime(verifiedAt.Value) : "—";
                    var verBy = string.IsNullOrWhiteSpace(verifiedBy) ? string.Empty : $" ({Enc(verifiedBy)})";
                    sb.AppendLine($"          <div class=\"success\">{Enc(targetLabel)} XN: <b>{Enc(verTime)}</b>{verBy}</div>");
                }
                else
                {
                    sb.AppendLine($"          <div class=\"primary\"><i>Chờ {Enc(targetLabel)} xác nhận</i></div>");
                }
            }
            sb.AppendLine("        </td>");
            sb.AppendLine("      </tr>");
        }

        sb.AppendLine("    </tbody>");
        sb.AppendLine("  </table>");
    }

    static void AppendSignatureTable(StringBuilder sb, DebtDocumentDetailDto doc, string originCode)
    {
        var originName = string.IsNullOrWhiteSpace(doc.OriginDepartmentName)
            ? GetDepartmentDisplayName(originCode)
            : doc.OriginDepartmentName;

        // Chỉ lãnh đạo phòng khách hàng ký duyệt; bên nhận là cán bộ tác nghiệp của các phòng có trong luồng.
        var receivers = new List<(string Title, string? Name)>();
        if (!IsDirectFlow(doc.WorkflowType))
            receivers.Add(("Cán bộ PQLN:", doc.PqlnReceiverName));
        if (doc.WorkflowType != WorkflowPkhPqln)
            receivers.Add((IsPgdInternal(doc.WorkflowType) ? "Cán bộ tác nghiệp:" : "Cán bộ PDVKH:", doc.PdvReceiverName));
        var receiverDepts = doc.WorkflowType switch
        {
            WorkflowDirectPdv => "Phòng Dịch vụ Khách hàng",
            WorkflowPkhPqln => "Phòng Quản lý nợ",
            WorkflowPgdInternal => $"{Enc(originName)} — Bộ phận Tác nghiệp",
            _ => "Phòng Quản lý nợ/ Phòng Dịch vụ Khách hàng"
        };

        sb.AppendLine("<table class=\"sign-table\">");
        sb.AppendLine($"  <tr><th colspan=\"2\">BÊN GIAO: {Enc(originName)}</th></tr>");
        sb.AppendLine("  <tr>");
        AppendSignatureCell(sb, "Cán bộ KH:", [Bold(doc.CreatedByUserName)]);
        AppendSignatureCell(sb, "Lãnh đạo Phòng KH:", SalesApprovalLines(doc));
        sb.AppendLine("  </tr>");
        sb.AppendLine($"  <tr><th colspan=\"2\">BÊN NHẬN: {receiverDepts}</th></tr>");
        sb.AppendLine("  <tr>");
        foreach (var (title, name) in receivers)
            AppendSignatureCell(sb, title, [Bold(name)], colSpan: 2 / receivers.Count);
        sb.AppendLine("  </tr>");
        sb.AppendLine("</table>");
    }

    /// <summary>Tên và thời gian lãnh đạo phòng khách hàng duyệt, lấy từ lần bấm duyệt gần nhất trên hệ thống.</summary>
    static List<string> SalesApprovalLines(DebtDocumentDetailDto doc)
    {
        // Hồ sơ bị trả về phải duyệt lại: không in lần duyệt cũ như thể vẫn còn hiệu lực.
        if (doc.Status is "PkhPendingSup" or "ReturnedToPkh")
            return ["Thời gian duyệt: <b>Chưa duyệt</b>"];

        var approvedAt = doc.SupPkhApprovedAt;
        var approver = doc.SupPkhApproverName;
        if (!approvedAt.HasValue)
        {
            var log = doc.CirculationHistory
                .Where(h => h.Action == "PkhSupApproved")
                .MaxBy(h => h.CreatedAt);
            approvedAt = log?.CreatedAt;
            approver ??= log?.PerformedByUserName;
        }

        return
        [
            Bold(approver),
            approvedAt.HasValue
                ? $"Thời gian duyệt: <b>{FormatSignTime(approvedAt.Value)}</b>"
                : "Thời gian duyệt: <b>Hệ thống không ghi nhận</b>"
        ];
    }

    /// <summary>Các dòng <paramref name="htmlLines"/> đã được mã hóa HTML.</summary>
    static void AppendSignatureCell(StringBuilder sb, string title, List<string> htmlLines, int colSpan = 1)
    {
        sb.AppendLine($"    <td colspan=\"{colSpan}\">");
        sb.AppendLine($"      <div class=\"sig-title\">{Enc(title)}</div>");
        sb.AppendLine("      <div class=\"sig-sub\">Ký, ghi rõ họ tên</div>");
        sb.AppendLine("      <div class=\"sig-space\"></div>");
        foreach (var line in htmlLines)
            sb.AppendLine($"      <div class=\"sig-line\">{line}</div>");
        sb.AppendLine("    </td>");
    }

    static string Bold(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : $"<b>{Enc(value)}</b>";

    static string FormatSignTime(DateTime utc)
    {
        var vn = (utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc).AddHours(7);
        return vn.ToString("HH'h'mm' phút, ngày 'dd'/'MM'/'yyyy");
    }

    static string GetItemTargetCode(DebtItemDto x, string workflowType)
    {
        if (IsDirectFlow(workflowType)) return DeptPdv;
        if (workflowType == WorkflowPkhPqln) return DeptPqln;
        if (!string.IsNullOrWhiteSpace(x.TargetDepartmentCode))
            return x.TargetDepartmentCode.Trim().ToUpperInvariant();
        if (string.Equals(x.SourceDepartmentCode, DeptPqln, StringComparison.OrdinalIgnoreCase))
            return DeptPdv;
        return DeptPqln;
    }

    static bool IsItemDone(DebtItemDto x, string workflowType)
    {
        if (!x.IsSupplemented) return false;
        return GetItemTargetCode(x, workflowType) == DeptPdv
            ? x.IsVerifiedByPdv
            : x.IsVerifiedByPqln;
    }

    static string PriorityLabel(string? priority) => priority?.Trim().ToLowerInvariant() switch
    {
        "low" => "Thấp",
        "high" => "Cao",
        "urgent" => "Khẩn",
        _ => "Bình thường"
    };

    static string Enc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
