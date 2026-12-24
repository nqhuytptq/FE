using DebtManagement.Shared.DTOs;

namespace DebtManagement.BlazorApp.Models;

/// <summary>Một nhóm chứng từ cùng phòng nợ và cùng phòng được nợ, để hiển thị trong danh sách hồ sơ.</summary>
public sealed record DebtItemGroup(
    string SourceCode,
    string TargetCode,
    int Paid,
    int Total,
    string? WaitingNote,
    IReadOnlyList<DebtItemPreviewDto> Shown,
    int HiddenCount,
    int HiddenPendingVerify,
    string AllNames)
{
    public const int MaxShown = 3;

    public bool IsDone => Paid >= Total;

    public static List<DebtItemGroup> Build(IReadOnlyList<DebtItemPreviewDto>? items, string? originCode)
    {
        if (items is not { Count: > 0 }) return [];

        // Hồ sơ cũ ghi chung nguồn "PKH": hiện theo phòng thật sự tạo hồ sơ.
        string Source(DebtItemPreviewDto x) => x.SourceCode == "PKH" && !string.IsNullOrWhiteSpace(originCode) ? originCode : x.SourceCode;

        // PQLN chỉ được trả PDV khi đã xác nhận đủ chứng từ của phòng bán hàng.
        var fromSales = items.Where(x => x.TargetCode == "PQLN").ToList();
        string? waitingNote = null;
        if (fromSales.Any(x => x.Tone != "success"))
        {
            var salesCode = Source(fromSales[0]);
            var supplemented = fromSales.Count(x => x.Tone is "success" or "primary");
            waitingNote = supplemented < fromSales.Count
                ? $"Chờ {salesCode} bổ sung đủ ({supplemented}/{fromSales.Count})"
                : $"Chờ PQLN xác nhận chứng từ {salesCode}";
        }

        return items
            .GroupBy(x => (SourceCode: Source(x), x.TargetCode))
            .OrderBy(g => g.Key.SourceCode == "PQLN")
            .Select(g =>
            {
                var paid = g.Count(x => x.Tone == "success");
                var waits = waitingNote != null && g.Key.SourceCode == "PQLN" && g.Any(x => x.Tone is "danger" or "rejected");
                // Chỉ liệt kê chứng từ còn phải theo dõi: nhóm đã trả đủ thu về một dòng,
                // nhóm chưa đến lượt trả thì không lặp lại tên chứng từ đang chờ.
                var listed = paid == g.Count()
                    ? []
                    : g.Where(x => !(waits && x.Tone == "danger"))
                        .OrderBy(x => x.Tone switch { "rejected" => 0, "danger" => 1, "primary" => 2, _ => 3 })
                        .ToList();
                var hidden = listed.Skip(MaxShown).ToList();
                return new DebtItemGroup(
                    g.Key.SourceCode, g.Key.TargetCode,
                    paid, g.Count(),
                    waits ? waitingNote : null,
                    listed.Take(MaxShown).ToList(),
                    hidden.Count,
                    hidden.Count(x => x.Tone == "primary"),
                    string.Join("\n", g.Select(x => $"{x.Name} (SL: {x.Quantity}) - {x.Label}")));
            })
            .ToList();
    }
}
