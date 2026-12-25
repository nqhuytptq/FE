using System.Globalization;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;

namespace DebtManagement.BlazorApp.Models;

/// <summary>Xuất Excel danh sách hồ sơ tiến độ theo tab và từ khóa đang xem. Cột ngày lọc được theo năm/tháng.</summary>
public static class ProgressListExporter
{
    private static readonly string[] Headers =
    [
        "STT", "Mã CIF", "Khách hàng", "Tên hồ sơ tiến độ", "Ngày bắt đầu", "Thời hạn (tháng)", "Ngày đến hạn",
        "Tình trạng", "Số ngày còn lại", "Ghi chú", "Hồ sơ gốc", "Phòng KH", "Người tạo", "Ngày tạo",
        "Ngày đóng", "Người đóng", "Lý do / ghi chú đóng"
    ];

    public static byte[] Build(IReadOnlyList<ProgressRecordDto> records, string scopeLine)
    {
        var s = new XlsxSheet("Hồ sơ tiến độ", "FF0B6E41");
        s.SetWidths(6, 16, 32, 38, 14, 12, 14, 16, 12, 34, 22, 11, 22, 17, 17, 22, 34);
        s.AddMergedBanner("DANH SÁCH HỒ SƠ TIẾN ĐỘ", Headers.Length, XlsxStyle.TitleBannerGreen, 28);
        s.AddMergedBanner(scopeLine, Headers.Length, XlsxStyle.Subtitle, 20);
        s.AddHeaderRow(XlsxStyle.HeaderGreen, 30, Headers);
        s.FreezeRows = 3;

        for (var i = 0; i < records.Count; i++)
        {
            var r = records[i];
            var red = r.State == ProgressConstants.StateOverdue;
            var text = red ? XlsxStyle.RowRedTextLeft : XlsxStyle.TextLeft;
            var code = red ? XlsxStyle.RowRedForcedTextLeft : XlsxStyle.ForcedTextLeft;
            var center = red ? XlsxStyle.RowRedTextCenter : XlsxStyle.TextCenter;
            var number = red ? XlsxStyle.RowRedIntRight : XlsxStyle.IntRight;
            var date = red ? XlsxStyle.RowRedDateCenter : XlsxStyle.DateCenter;
            var dateTime = red ? XlsxStyle.RowRedDateTimeCenter : XlsxStyle.DateTimeCenter;

            XlsxCell Date(int col, DateOnly d) => XlsxSheet.Date(col, d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), date, center);
            XlsxCell Time(int col, DateTime? t) => t == null ? XlsxSheet.Text(col, "", center) : XlsxSheet.DateTimeCell(col, t.Value, dateTime, center);

            var longest = Math.Max(Math.Max(r.RecordName.Length / 38, r.CustomerName.Length / 32), (r.Notes?.Length ?? 0) / 36);
            s.NextRow(21 + 14 * Math.Min(longest, 6)).Cells.AddRange(
            [
                XlsxSheet.Number(1, i + 1, center),
                XlsxSheet.Text(2, r.CustomerCif, code),
                XlsxSheet.Text(3, r.CustomerName, text),
                XlsxSheet.Text(4, r.RecordName, text),
                Date(5, r.StartDate),
                XlsxSheet.Number(6, r.TermMonths, number),
                Date(7, r.DueDate),
                XlsxSheet.Text(8, ProgressConstants.StateLabel(r.State), center),
                r.Status == ProgressConstants.StatusActive ? XlsxSheet.Number(9, r.DaysLeft, number) : XlsxSheet.Text(9, "", center),
                XlsxSheet.Text(10, r.Notes, text),
                XlsxSheet.Text(11, r.SourceDocumentNumber ?? "Tạo thủ công", code),
                XlsxSheet.Text(12, r.SourceDepartmentCode, center),
                XlsxSheet.Text(13, r.CreatedByName, text),
                Time(14, r.CreatedAt),
                Time(15, r.ClosedAt),
                XlsxSheet.Text(16, r.ClosedByName, text),
                XlsxSheet.Text(17, r.CloseReason, text)
            ]);
        }
        s.SetAutoFilter(3, Math.Max(3, s.CurrentRow), Headers.Length);
        return SimpleXlsxExporter.BuildWorkbook(s);
    }
}
