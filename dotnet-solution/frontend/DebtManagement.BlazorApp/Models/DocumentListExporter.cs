using System.Globalization;
using DebtManagement.Shared.DTOs;
using static DebtManagement.BlazorApp.Models.DebtUiHelpers;
using static DebtManagement.Shared.Constants.WorkflowConstants;

namespace DebtManagement.BlazorApp.Models;

/// <summary>Người xuất và phạm vi đang xem, ghi ở đầu file để biết danh sách được lọc thế nào.</summary>
public sealed record DocumentListExportContext(
    Guid? ViewerId, string? ViewerName, string? ViewerDept, string? ViewerRole,
    string TabLabel, string FilterDesc, DateTime VnNow);

/// <summary>
/// Xuất Excel danh sách hồ sơ theo đúng tab và bộ lọc đang xem.
/// Trạng thái, phòng và người phụ trách lấy theo quyền của người xem, giống trên màn hình.
/// </summary>
public static class DocumentListExporter
{
    private sealed record Row(
        DebtDocumentDto Doc, string Dept, string Status, string Handler, string? Action,
        IReadOnlyList<DebtItemPreviewDto> Items, DebtDueInfo? UrgentDue, int OverdueCount)
    {
        public int Paid => Math.Min(Doc.SupplementedDebtItems, Doc.TotalDebtItems);
        public int Unpaid => Doc.TotalDebtItems - Paid;
    }

    public static byte[] Build(
        IReadOnlyList<DebtDocumentDto> docs,
        IReadOnlyDictionary<Guid, DebtDueInfo> dueInfos,
        DocumentListExportContext ctx)
    {
        // Cùng thứ tự với màn hình: khách hàng Công ty trước, Cá nhân sau
        var rows = docs.OrderBy(d => d.CustomerType == "individual").Select(d => ToRow(d, dueInfos, ctx)).ToList();
        return SimpleXlsxExporter.BuildWorkbook(
            BuildDocumentSheet(rows, ctx), BuildItemSheet(rows, dueInfos, ctx), BuildSummarySheet(rows, ctx));
    }

    private static Row ToRow(DebtDocumentDto d, IReadOnlyDictionary<Guid, DebtDueInfo> dueInfos, DocumentListExportContext ctx)
    {
        var items = d.DebtItemPreviews ?? [];
        var openDues = items
            .Where(x => !x.SupplementedAt.HasValue && dueInfos.ContainsKey(x.ItemId))
            .Select(x => dueInfos[x.ItemId])
            .OrderBy(x => x.SortRank).ThenBy(x => x.DueDate ?? DateOnly.MaxValue)
            .ToList();

        return new Row(
            d,
            EffectiveDeptCode(d, ctx.ViewerDept, ctx.ViewerRole) ?? "—",
            DocumentStatusLabel(d.Status, d.WorkflowType, d.PktConfirmedAt, d.PdvFinalVerifierId, d.PktTransferEnabled, ctx.ViewerDept, ctx.ViewerRole),
            CurrentHandlerText(d, ctx.ViewerDept, ctx.ViewerRole) ?? "—",
            GetMyActionLabel(d, ctx.ViewerId, ctx.ViewerDept, ctx.ViewerRole),
            items,
            openDues.FirstOrDefault(),
            openDues.Count(x => x.State == DebtDueStates.Overdue));
    }

    private static XlsxSheet BuildDocumentSheet(List<Row> rows, DocumentListExportContext ctx)
    {
        string[] headers =
        [
            "STT", "Số văn bản", "Khách hàng", "Mã CIF", "Loại KH", "Luồng xử lý", "Mức ưu tiên", "Ngày phát sinh",
            "Phòng đang giữ", "Trạng thái HS", "Người phụ trách", "Việc của tôi", "Phòng tạo", "CB tạo", "CB PQLN", "CB PDV / Tác nghiệp",
            "Tổng CT nợ", "CT đã trả", "CT còn nợ", "Tên CT còn nợ", "Hạn gần nhất", "Tình trạng hạn", "Số CT quá hạn",
            "Ngày đi bút toán", "Cập nhật lần cuối", "Lý do trả lại"
        ];
        var s = NewSheet("1. Danh sách hồ sơ", "FF0A7A42", "DANH SÁCH HỒ SƠ — " + ctx.TabLabel.ToUpperInvariant(),
            XlsxStyle.TitleBannerGreen, XlsxStyle.HeaderGreen, headers, ctx, rows.Count + " hồ sơ",
            6, 22, 28, 15, 11, 18, 11, 13, 11, 24, 22, 18, 10, 22, 22, 22, 9, 9, 9, 40, 13, 40, 10, 17, 17, 34);

        for (var i = 0; i < rows.Count; i++)
        {
            var (d, st) = (rows[i].Doc, RowStyles.For(rows[i].OverdueCount > 0, i));
            var isReturned = EffectiveStatusForViewer(d.Status, ctx.ViewerDept, ctx.ViewerRole, d.WorkflowType)
                is "ReturnedToPkh" or "ReturnedToPqln" or "PktRejected";
            var returnReason = d.Status == "PktRejected" ? d.PktRejectReason : d.ReturnReason;

            Fill(s, st,
                i + 1, new Code(d.DocumentNumber), d.CustomerName, new Code(d.CustomerCif),
                d.CustomerType == "individual" ? "Cá nhân" : "Công ty",
                WorkflowBadgeText(d.WorkflowType), d.Priority is "high" or "urgent" ? "Khẩn" : "Thường",
                ParseIsoDate(d.IssueDate), new Center(rows[i].Dept), rows[i].Status, rows[i].Handler, rows[i].Action,
                new Center(d.OriginDepartmentCode ?? DeptPkh), d.CreatedByUserName, d.PqlnReceiverName, d.PdvReceiverName,
                d.TotalDebtItems, rows[i].Paid, rows[i].Unpaid,
                string.Join("; ", rows[i].Items.Where(x => x.Tone != "success").Select(x => $"{x.Name} (SL: {x.Quantity})")),
                rows[i].UrgentDue?.DueDate, rows[i].UrgentDue?.FullText, rows[i].OverdueCount,
                d.EntryPostedAt, d.UpdatedAt, isReturned ? returnReason : null);
        }
        return Finish(s, headers.Length);
    }

    private static XlsxSheet BuildItemSheet(
        List<Row> rows, IReadOnlyDictionary<Guid, DebtDueInfo> dueInfos, DocumentListExportContext ctx)
    {
        string[] headers =
        [
            "STT", "Số văn bản", "Khách hàng", "Mã CIF", "Luồng xử lý", "Ngày phát sinh", "Trạng thái HS", "Người phụ trách",
            "Tên chứng từ nợ", "SL", "Phòng nợ", "Nợ phòng", "Trạng thái CT", "Hạn bổ sung", "Tình trạng hạn", "Số ngày trễ",
            "Ngày bổ sung", "Ngày xác nhận", "Lý do từ chối"
        ];
        var all = rows.SelectMany(r => r.Items.Select(x => (Row: r, Item: x))).ToList();
        var s = NewSheet("2. Chi tiết chứng từ", "FF1D63D0", "CHI TIẾT CHỨNG TỪ NỢ — " + ctx.TabLabel.ToUpperInvariant(),
            XlsxStyle.TitleBannerBlue, XlsxStyle.HeaderBlue, headers, ctx, all.Count + " chứng từ",
            6, 22, 28, 15, 18, 13, 24, 22, 32, 7, 11, 11, 16, 13, 40, 10, 17, 17, 34);

        for (var i = 0; i < all.Count; i++)
        {
            var (r, x) = all[i];
            var due = dueInfos.GetValueOrDefault(x.ItemId);
            Fill(s, RowStyles.For(due?.State == DebtDueStates.Overdue, i),
                i + 1, new Code(r.Doc.DocumentNumber), r.Doc.CustomerName, new Code(r.Doc.CustomerCif),
                WorkflowBadgeText(r.Doc.WorkflowType), ParseIsoDate(r.Doc.IssueDate), r.Status, r.Handler,
                x.Name, x.Quantity, new Center(DebtSourceLabel(x.SourceCode, r.Doc.WorkflowType)), new Center(DebtTargetLabel(x.TargetCode, r.Doc.WorkflowType)), new Badge(x.Label, x.Tone),
                due?.DueDate, due?.FullText, due?.LateDays ?? 0, x.SupplementedAt, x.VerifiedAt, x.RejectReason);
        }
        return Finish(s, headers.Length);
    }

    private static XlsxSheet BuildSummarySheet(List<Row> rows, DocumentListExportContext ctx)
    {
        const int cols = 7;
        var s = new XlsxSheet("3. Tổng hợp", "FF334155");
        s.SetWidths(6, 34, 13, 13, 13, 13, 15);
        s.AddMergedBanner("TỔNG HỢP — " + ctx.TabLabel.ToUpperInvariant(), cols, XlsxStyle.TitleBannerSlate, 28);
        s.AddMergedBanner(ScopeLine(ctx, rows.Count + " hồ sơ"), cols, XlsxStyle.Subtitle, 20);

        void Section(string title, string label, Func<Row, string> key)
        {
            s.AddBlankRow(10);
            s.AddMergedBanner(title, cols, XlsxStyle.SectionBanner, 23);
            s.AddHeaderRow(XlsxStyle.HeaderSlate, 28, "STT", label, "Số hồ sơ", "Tổng CT nợ", "CT đã trả", "CT còn nợ", "CT quá hạn");
            var first = s.CurrentRow + 1;
            var groups = rows.GroupBy(key).OrderByDescending(g => g.Sum(x => x.OverdueCount)).ThenByDescending(g => g.Count()).ToList();
            for (var i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                Fill(s, RowStyles.For(false, i), i + 1, g.Key, g.Count(), g.Sum(x => x.Doc.TotalDebtItems),
                    g.Sum(x => x.Paid), g.Sum(x => x.Unpaid), g.Sum(x => x.OverdueCount));
            }

            var last = s.CurrentRow;
            var total = s.NextRow(22);
            total.Cells.Add(XlsxSheet.Text(1, "", XlsxStyle.TotalLabel));
            total.Cells.Add(XlsxSheet.Text(2, "TỔNG CỘNG", XlsxStyle.TotalLabel));
            int[] sums =
            [
                rows.Count, rows.Sum(x => x.Doc.TotalDebtItems), rows.Sum(x => x.Paid),
                rows.Sum(x => x.Unpaid), rows.Sum(x => x.OverdueCount)
            ];
            for (var c = 3; c <= cols; c++)
            {
                var col = XlsxSheet.ColLetter(c);
                total.Cells.Add(XlsxSheet.Formula(c, $"SUM({col}{first}:{col}{last})", sums[c - 3], XlsxStyle.TotalInt));
            }
        }

        Section("I. THEO NGƯỜI PHỤ TRÁCH", "Người phụ trách", x => x.Handler);
        Section("II. THEO TRẠNG THÁI HỒ SƠ", "Trạng thái", x => x.Status);
        Section("III. THEO PHÒNG ĐANG GIỮ", "Phòng", x => x.Dept);
        return s;
    }

    // ---- Ghi ô ----
    private sealed record Code(string? Value);
    private sealed record Center(string? Value);
    private sealed record Badge(string Value, string Tone);

    private sealed record RowStyles(XlsxStyle Text, XlsxStyle Code, XlsxStyle Center, XlsxStyle Int, XlsxStyle Date, XlsxStyle DateTime)
    {
        private static readonly RowStyles Overdue = new(XlsxStyle.RowRedTextLeft, XlsxStyle.RowRedForcedTextLeft,
            XlsxStyle.RowRedTextCenter, XlsxStyle.RowRedIntRight, XlsxStyle.RowRedDateCenter, XlsxStyle.RowRedDateTimeCenter);
        private static readonly RowStyles Zebra = new(XlsxStyle.ZebraTextLeft, XlsxStyle.ZebraForcedTextLeft,
            XlsxStyle.ZebraTextCenter, XlsxStyle.ZebraIntRight, XlsxStyle.ZebraDateCenter, XlsxStyle.ZebraDateTimeCenter);
        private static readonly RowStyles Plain = new(XlsxStyle.TextLeft, XlsxStyle.ForcedTextLeft,
            XlsxStyle.TextCenter, XlsxStyle.IntRight, XlsxStyle.DateCenter, XlsxStyle.DateTimeCenter);

        public static RowStyles For(bool overdue, int index) => overdue ? Overdue : index % 2 == 1 ? Zebra : Plain;
    }

    private static void Fill(XlsxSheet sheet, RowStyles st, params object?[] values)
    {
        var row = sheet.NextRow(21);
        for (var i = 0; i < values.Length; i++)
        {
            var col = i + 1;
            row.Cells.Add(values[i] switch
            {
                int n => XlsxSheet.Number(col, n, col == 1 ? st.Center : st.Int),
                DateOnly d => XlsxSheet.Date(col, d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), st.Date, st.Center),
                DateTime t => XlsxSheet.DateTimeCell(col, t, st.DateTime, st.Center),
                Code c => XlsxSheet.Text(col, c.Value, st.Code),
                Center c => XlsxSheet.Text(col, c.Value, st.Center),
                Badge b => XlsxSheet.Text(col, b.Value, b.Tone switch
                {
                    "success" => XlsxStyle.BadgeGreen,
                    "primary" => XlsxStyle.BadgeBlue,
                    _ => XlsxStyle.BadgeRed
                }),
                var other => XlsxSheet.Text(col, other as string, st.Text)
            });
        }
    }

    private static XlsxSheet NewSheet(
        string name, string color, string title, XlsxStyle titleStyle, XlsxStyle headerStyle,
        string[] headers, DocumentListExportContext ctx, string count, params double[] widths)
    {
        var s = new XlsxSheet(name, color);
        s.SetWidths(widths);
        s.AddMergedBanner(title, headers.Length, titleStyle, 28);
        s.AddMergedBanner(ScopeLine(ctx, count), headers.Length, XlsxStyle.Subtitle, 20);
        s.AddHeaderRow(headerStyle, 30, headers);
        s.FreezeRows = 3;
        return s;
    }

    private static XlsxSheet Finish(XlsxSheet s, int columns)
    {
        s.SetAutoFilter(3, Math.Max(3, s.CurrentRow), columns);
        return s;
    }

    private static string ScopeLine(DocumentListExportContext ctx, string count)
        => $"Xuất lúc {ctx.VnNow:dd/MM/yyyy HH:mm} | Người xuất: {ctx.ViewerName ?? "—"} ({ctx.ViewerDept ?? "—"}) | {count} | Bộ lọc: {ctx.FilterDesc}";

    private static DateOnly? ParseIsoDate(string? raw)
        => DateOnly.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
