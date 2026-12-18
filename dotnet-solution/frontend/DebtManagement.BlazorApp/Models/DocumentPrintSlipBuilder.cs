using System.Net;
using System.Text;
using DebtManagement.Shared.DTOs;
using static DebtManagement.BlazorApp.Models.DebtUiHelpers;
using static DebtManagement.Shared.Constants.WorkflowConstants;

namespace DebtManagement.BlazorApp.Models;

public static class DocumentPrintSlipBuilder
{
    static readonly string[] StandardStepLabelsLegacy =
    [
        "Khởi tạo", "SUP duyệt", "PQLN xử lý", "PDV xử lý", "Hoàn tất"
    ];

    static readonly string[] StandardStepLabelsWithPkt =
    [
        "Khởi tạo", "SUP duyệt", "PQLN xử lý", "PDV xử lý", "Bàn giao PKT", "Hoàn tất"
    ];

    static readonly string[] DirectPdvStepLabels =
    [
        "Khởi tạo", "SUP duyệt", "PDV xử lý", "Hoàn tất"
    ];

    static readonly string[] PkhPqlnStepLabels =
    [
        "Khởi tạo", "SUP duyệt", "PQLN xử lý", "Hoàn tất"
    ];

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
        string? printedByName,
        Func<CirculationHistoryDto, string> formatActionLabel,
        Func<CirculationHistoryDto, string> formatDeptFlow)
    {
        var originCode = string.IsNullOrWhiteSpace(doc.OriginDepartmentCode)
            ? DeptPkh
            : doc.OriginDepartmentCode.Trim();
        var isDirectPdv = doc.WorkflowType == WorkflowDirectPdv;
        var isPkhPqln = doc.WorkflowType == WorkflowPkhPqln;
        var canViewPktSteps = CanSeePktWorkflow(viewerDeptCode, viewerRole);
        var st = doc.Status ?? string.Empty;
        var effectiveSt = EffectiveStatusForViewer(st, viewerDeptCode, viewerRole);
        var isEffectiveCompleted = effectiveSt == "Completed";
        var displayDeptName = (!canViewPktSteps && IsPktTransitionStatus(st))
            ? "Phòng Dịch vụ khách hàng"
            : (doc.CurrentDepartmentName ?? "—");
        var statusText = StatusLabel(st, viewerDeptCode, viewerRole);

        var pkhItems = doc.DebtItems
            .Where(x => IsSalesDept(x.SourceDepartmentCode ?? originCode))
            .ToList();
        var pqlnItems = doc.DebtItems
            .Where(x => string.Equals(x.SourceDepartmentCode, DeptPqln, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var totalItems = doc.DebtItems.Count;
        var completedItems = doc.DebtItems.Count(x => IsItemDone(x, doc.WorkflowType));
        var totalPct = totalItems == 0 ? 100 : (int)Math.Round(100.0 * completedItems / totalItems);

        var stepLabels = GetStepLabels(doc.WorkflowType, canViewPktSteps);
        var stepIdx = CurrentStepIndex(st, doc.WorkflowType, canViewPktSteps);

        var orderedHistory = doc.CirculationHistory
            .Where(h => canViewPktSteps || h.Action is not ("PdvTransferredToPkt" or "PktReceived" or "PktConfirmedReceive" or "PktRejectedReceive"))
            .OrderByDescending(x => x.CreatedAt)
            .ToList();

        var workflowFullText = isDirectPdv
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
                margin: 11mm 13mm;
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
            .stepper {
                display: flex;
                justify-content: space-between;
                align-items: flex-start;
                margin: 14px 0 12px 0;
                padding: 10px 8px;
                border: 1px solid #e5e7eb;
                border-radius: 8px;
                background: #f9fafb;
                break-inside: avoid;
                page-break-inside: avoid;
            }
            .step-item {
                flex: 1;
                text-align: center;
                position: relative;
            }
            .step-item:not(:last-child)::after {
                content: '';
                position: absolute;
                top: 12px;
                left: 50%;
                width: 100%;
                height: 2px;
                background: #d1d5db;
                z-index: 0;
            }
            .step-item.done:not(:last-child)::after {
                background: #0a7a42;
            }
            .step-circle {
                position: relative;
                z-index: 1;
                width: 24px;
                height: 24px;
                border-radius: 50%;
                margin: 0 auto 4px auto;
                display: flex;
                align-items: center;
                justify-content: center;
                font-size: 11px;
                font-weight: 700;
                background: #ffffff;
                border: 2px solid #d1d5db;
                color: #6b7280;
            }
            .step-item.done .step-circle {
                background: #0a7a42;
                border-color: #0a7a42;
                color: #ffffff;
            }
            .step-item.current .step-circle {
                background: #ffffff;
                border-color: #0a7a42;
                color: #0a7a42;
            }
            .step-label {
                font-size: 10.5px;
                color: #4b5563;
                font-weight: 500;
            }
            .step-item.done .step-label,
            .step-item.current .step-label {
                color: #111827;
                font-weight: 700;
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
                padding: 6px 12px;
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
            .signatures {
                margin-top: 18px;
                display: table;
                width: 100%;
                table-layout: fixed;
                break-inside: avoid;
                page-break-inside: avoid;
            }
            .sig-col {
                display: table-cell;
                text-align: center;
                vertical-align: top;
                padding: 0 8px;
            }
            .sig-title {
                font-size: 11px;
                font-weight: 700;
                color: #111827;
            }
            .sig-sub {
                font-size: 9.5px;
                color: #6b7280;
                font-style: italic;
                margin-top: 2px;
            }
            .sig-space {
                height: 56px;
            }
            .sig-name {
                font-size: 11px;
                font-weight: 600;
                color: #111827;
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

        // 4. Tiến trình xử lý (Stepper)
        sb.AppendLine("<div class=\"stepper\">");
        for (var i = 0; i < stepLabels.Length; i++)
        {
            var sNumber = i + 1;
            var css = sNumber < stepIdx
                ? "done"
                : (sNumber == stepIdx ? (isEffectiveCompleted ? "done" : "current") : string.Empty);
            var marker = (sNumber < stepIdx || (sNumber == stepLabels.Length && isEffectiveCompleted))
                ? "&#10003;"
                : sNumber.ToString();
            sb.AppendLine($"  <div class=\"step-item {css}\">");
            sb.AppendLine($"    <div class=\"step-circle\">{marker}</div>");
            sb.AppendLine($"    <div class=\"step-label\">{Enc(stepLabels[i])}</div>");
            sb.AppendLine("  </div>");
        }
        sb.AppendLine("</div>");

        // 5. Thông tin chung hồ sơ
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
            handlerCells.Add($"<span class=\"info-lbl\">PDV xử lý:</span> <b>{Enc(doc.PdvReceiverName ?? "Chưa nhận")}</b>");
        }
        if (canViewPktSteps && !isDirectPdv && !isPkhPqln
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

        // 6. Chứng từ nợ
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

        // 7. Luồng theo dõi (Lịch sử xử lý)
        sb.AppendLine("<div class=\"section\">");
        sb.AppendLine("  <div class=\"section-head\"><span>Luồng theo dõi (Lịch sử xử lý)</span><span class=\"section-head-sub\">Mới nhất ở trên</span></div>");
        if (orderedHistory.Count == 0)
        {
            sb.AppendLine("  <div class=\"empty-row\">Chưa có lịch sử xử lý.</div>");
        }
        else
        {
            sb.AppendLine("  <table class=\"data-table\">");
            sb.AppendLine("    <thead>");
            sb.AppendLine("      <tr>");
            sb.AppendLine("        <th class=\"text-center\" style=\"width: 34px;\">STT</th>");
            sb.AppendLine("        <th style=\"width: 112px;\">Thời gian</th>");
            sb.AppendLine("        <th style=\"width: 138px;\">Bước xử lý</th>");
            sb.AppendLine("        <th>Nội dung / Ghi chú</th>");
            sb.AppendLine("        <th style=\"width: 155px;\">Người thực hiện · Phòng</th>");
            sb.AppendLine("      </tr>");
            sb.AppendLine("    </thead>");
            sb.AppendLine("    <tbody>");
            for (var i = 0; i < orderedHistory.Count; i++)
            {
                var h = orderedHistory[i];
                var actionText = formatActionLabel(h);
                var deptFlow = formatDeptFlow(h);
                var displayNote = h.Notes;
                if (!canViewPktSteps && !string.IsNullOrWhiteSpace(displayNote))
                {
                    displayNote = displayNote
                        .Replace("— Chờ cán bộ PDV chuyển toàn bộ hồ sơ sang PKT", "— Hồ sơ Hoàn tất")
                        .Replace("— Chờ chuyển toàn bộ hồ sơ sang PKT", "— Hồ sơ Hoàn tất");
                }

                sb.AppendLine("      <tr>");
                sb.AppendLine($"        <td class=\"text-center muted\">{i + 1}</td>");
                sb.AppendLine($"        <td class=\"mono\">{Enc(FormatFullVnTime(h.CreatedAt))}</td>");
                sb.AppendLine($"        <td><b>{Enc(actionText)}</b></td>");
                sb.AppendLine($"        <td>{Enc(string.IsNullOrWhiteSpace(displayNote) ? "—" : displayNote)}</td>");
                sb.AppendLine("        <td>");
                sb.AppendLine($"          <div><b>{Enc(h.PerformedByUserName ?? "—")}</b></div>");
                if (!string.IsNullOrWhiteSpace(deptFlow))
                {
                    sb.AppendLine($"          <div class=\"muted\" style=\"font-size: 10px;\">{Enc(deptFlow)}</div>");
                }
                sb.AppendLine("        </td>");
                sb.AppendLine("      </tr>");
            }
            sb.AppendLine("    </tbody>");
            sb.AppendLine("  </table>");
        }
        sb.AppendLine("</div>");

        // 8. Khung chữ ký xác nhận
        var signatures = BuildSignatureColumns(doc, originCode, isDirectPdv, isPkhPqln, canViewPktSteps);
        sb.AppendLine("<div class=\"signatures\">");
        foreach (var sig in signatures)
        {
            sb.AppendLine("  <div class=\"sig-col\">");
            sb.AppendLine($"    <div class=\"sig-title\">{Enc(sig.Title)}</div>");
            sb.AppendLine("    <div class=\"sig-sub\">(Ký, ghi rõ họ tên)</div>");
            sb.AppendLine("    <div class=\"sig-space\"></div>");
            if (!string.IsNullOrWhiteSpace(sig.PersonName))
            {
                sb.AppendLine($"    <div class=\"sig-name\">{Enc(sig.PersonName)}</div>");
            }
            sb.AppendLine("  </div>");
        }
        sb.AppendLine("</div>");

        // 9. Chân phiếu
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
        sb.AppendLine($"  <div class=\"group-title\"><span>Chứng từ {Enc(groupDeptCode)}</span><span>{doneCount}/{items.Count}</span></div>");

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
        sb.AppendLine("        <th style=\"width: 190px;\">Mốc thời gian</th>");
        sb.AppendLine("      </tr>");
        sb.AppendLine("    </thead>");
        sb.AppendLine("    <tbody>");

        for (var i = 0; i < items.Count; i++)
        {
            var it = items[i];
            var targetCode = GetItemTargetCode(it, workflowType);
            var isVerified = targetCode == DeptPdv ? it.IsVerifiedByPdv : it.IsVerifiedByPqln;
            var verifiedAt = targetCode == DeptPdv ? it.PdvVerifiedAt : it.PqlnVerifiedAt;
            var verifiedBy = targetCode == DeptPdv ? it.PdvVerifiedByUserName : it.PqlnVerifiedByUserName;
            var isRejected = !it.IsSupplemented && !string.IsNullOrWhiteSpace(it.LastRejectReason);
            var sourceCode = string.IsNullOrWhiteSpace(it.SourceDepartmentCode) ? groupDeptCode : it.SourceDepartmentCode;

            string statusPill;
            if (isRejected)
                statusPill = "<span class=\"pill pill-red\">Bị từ chối</span>";
            else if (!it.IsSupplemented)
                statusPill = "<span class=\"pill pill-amber\">Chưa bổ sung</span>";
            else if (!isVerified)
                statusPill = $"<span class=\"pill pill-blue\">Chờ {Enc(targetCode)} XN</span>";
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
                sb.AppendLine($"          <div class=\"danger\" style=\"font-size: 10px;\">Từ chối bởi {Enc(it.RejectedByDepartmentCode ?? "—")} ({Enc(it.RejectedByUserName ?? "—")}): <b>{Enc(it.LastRejectReason)}</b>{rejTime}</div>");
            }
            sb.AppendLine("        </td>");
            sb.AppendLine($"        <td class=\"text-center\"><b>{Math.Max(1, it.Quantity)}</b></td>");
            sb.AppendLine($"        <td class=\"text-center\"><span class=\"pill {targetPillClass}\">Nợ {Enc(targetCode)}</span></td>");
            sb.AppendLine($"        <td class=\"text-center\">{statusPill}</td>");
            sb.AppendLine("        <td style=\"font-size: 10.2px;\">");
            if (it.CreatedAt != default)
            {
                sb.AppendLine($"          <div>{Enc(sourceCode)} tạo: <b>{Enc(FormatFullVnTime(it.CreatedAt))}</b></div>");
            }
            if (it.IsSupplemented)
            {
                var suppDept = string.Equals(groupDeptCode, DeptPqln, StringComparison.OrdinalIgnoreCase) ? DeptPqln : originCode;
                var suppTime = it.SupplementedAt.HasValue ? FormatFullVnTime(it.SupplementedAt.Value) : "—";
                var suppBy = string.IsNullOrWhiteSpace(it.SupplementedByUserName) ? string.Empty : $" ({Enc(it.SupplementedByUserName)})";
                sb.AppendLine($"          <div>{Enc(suppDept)} bổ sung: <b>{Enc(suppTime)}</b>{suppBy}</div>");
                if (isVerified)
                {
                    var verTime = verifiedAt.HasValue ? FormatFullVnTime(verifiedAt.Value) : "—";
                    var verBy = string.IsNullOrWhiteSpace(verifiedBy) ? string.Empty : $" ({Enc(verifiedBy)})";
                    sb.AppendLine($"          <div class=\"success\">{Enc(targetCode)} XN: <b>{Enc(verTime)}</b>{verBy}</div>");
                }
                else
                {
                    sb.AppendLine($"          <div class=\"primary\"><i>Chờ {Enc(targetCode)} xác nhận</i></div>");
                }
            }
            sb.AppendLine("        </td>");
            sb.AppendLine("      </tr>");
        }

        sb.AppendLine("    </tbody>");
        sb.AppendLine("  </table>");
    }

    static List<(string Title, string? PersonName)> BuildSignatureColumns(
        DebtDocumentDetailDto doc,
        string originCode,
        bool isDirectPdv,
        bool isPkhPqln,
        bool canViewPktSteps)
    {
        if (isDirectPdv)
        {
            return
            [
                ($"Cán bộ khởi tạo ({originCode})", doc.CreatedByUserName),
                ($"SUP {originCode} phê duyệt", doc.SupPkhApproverName),
                ("Cán bộ PDV xử lý", doc.PdvReceiverName)
            ];
        }

        if (isPkhPqln)
        {
            return
            [
                ($"Cán bộ khởi tạo ({originCode})", doc.CreatedByUserName),
                ($"SUP {originCode} phê duyệt", doc.SupPkhApproverName),
                ("Cán bộ PQLN xử lý", doc.PqlnReceiverName)
            ];
        }

        var cols = new List<(string Title, string? PersonName)>
        {
            ($"Cán bộ khởi tạo ({originCode})", doc.CreatedByUserName),
            ("Cán bộ PQLN xử lý", doc.PqlnReceiverName),
            ("Cán bộ PDV xử lý", doc.PdvReceiverName)
        };
        if (canViewPktSteps)
        {
            cols.Add(("Cán bộ PKT tiếp nhận", doc.PktReceiverName));
        }
        return cols;
    }

    static string[] GetStepLabels(string workflowType, bool canViewPkt) => workflowType switch
    {
        WorkflowDirectPdv => DirectPdvStepLabels,
        WorkflowPkhPqln => PkhPqlnStepLabels,
        _ => canViewPkt ? StandardStepLabelsWithPkt : StandardStepLabelsLegacy
    };

    static int CurrentStepIndex(string status, string workflowType, bool canViewPkt) => workflowType switch
    {
        WorkflowDirectPdv => status switch
        {
            "PkhPendingSup" or "ReturnedToPkh" => 1,
            "PdvPendingReceive" => 2,
            "PdvReceived" or "PdvEntryPosted" or "PdvEntryApproved" => 3,
            "Completed" => 4,
            _ => 1
        },
        WorkflowPkhPqln => status switch
        {
            "PkhPendingSup" or "ReturnedToPkh" => 1,
            "PqlnPendingReceive" => 2,
            "PqlnReceived" or "PqlnPendingSup" or "ReturnedToPqln" or "PqlnApproved" => 3,
            "Completed" => 4,
            _ => 1
        },
        _ when !canViewPkt => EffectiveStatusForViewer(status, DeptPkh, null) switch
        {
            "PkhPendingSup" or "ReturnedToPkh" => 1,
            "PqlnPendingReceive" => 2,
            "PqlnReceived" or "PqlnPendingSup" or "ReturnedToPqln" => 3,
            "PdvPendingReceive" or "PdvReceived" or "PdvEntryPosted" or "PdvEntryApproved" => 4,
            "Completed" => 5,
            _ => 1
        },
        _ => status switch
        {
            "PkhPendingSup" or "ReturnedToPkh" => 1,
            "PqlnPendingReceive" => 2,
            "PqlnReceived" or "PqlnPendingSup" or "ReturnedToPqln" => 3,
            "PdvPendingReceive" or "PdvReceived" or "PdvEntryPosted" or "PdvEntryApproved" => 4,
            "PdvPendingTransferPkt" or "PktPendingReceive" or "PktReceived" or "PktRejected" => 5,
            "Completed" => 6,
            _ => 1
        }
    };

    static string GetItemTargetCode(DebtItemDto x, string workflowType)
    {
        if (workflowType == WorkflowDirectPdv) return DeptPdv;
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
