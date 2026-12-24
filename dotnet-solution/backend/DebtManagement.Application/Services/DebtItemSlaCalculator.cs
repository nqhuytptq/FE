using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using static DebtManagement.Application.Services.DebtDocumentRules;

namespace DebtManagement.Application.Services;

/// <summary>
/// Cách tính hạn bổ sung chứng từ nợ, dùng chung cho chấm điểm KPI và báo cáo SUP
/// để ngày hạn hiển thị luôn trùng với ngày dùng để trừ điểm.
/// </summary>
public static class DebtItemSlaCalculator
{
    private const int DueSoonWorkingDays = 2;

    public static DateOnly ToVnDate(DateTime dt)
    {
        var vn = dt.Kind == DateTimeKind.Local ? dt.ToUniversalTime().AddHours(7) : dt.AddHours(7);
        return DateOnly.FromDateTime(vn);
    }

    /// <summary>Mốc bắt đầu tính SLA của hồ sơ; null nếu hồ sơ chưa tới mốc đó.</summary>
    public static DateTime? ResolveWorkflowStartUtc(DebtDocument doc, string wf)
    {
        if (wf == WorkflowConstants.WorkflowPkhPqln)
            return doc.PqlnApprovedAt ?? doc.SupPqlnApprovedAt;

        return doc.EntryPostedAt ?? doc.SupPdvApprovedEntryAt;
    }

    /// <summary>
    /// Ngày bắt đầu SLA của chặng sau = ngày bổ sung chứng từ cuối cùng trong <paramref name="requiredItems"/>,
    /// không sớm hơn ngày đi bút toán. Trả về null nếu còn chứng từ chưa bổ sung (hoặc đang bị từ chối).
    /// </summary>
    public static DateOnly? ResolveStageStart(
        DateOnly entryPostedDate, IEnumerable<DebtItem> requiredItems, bool includePqlnVerification = false)
    {
        var start = entryPostedDate;
        foreach (var item in requiredItems)
        {
            if (!item.IsSupplemented || !item.SupplementedAt.HasValue)
                return null;

            var supplementedDate = ToVnDate(item.SupplementedAt.Value);
            if (supplementedDate > start)
                start = supplementedDate;

            if (includePqlnVerification && item.PqlnVerifiedAt.HasValue && ToVnDate(item.PqlnVerifiedAt.Value) > start)
                start = ToVnDate(item.PqlnVerifiedAt.Value);
        }
        return start;
    }

    public static int ResolveItemSlaDays(KpiConfig cfg, string wf, string sourceCode, string targetCode)
    {
        if (wf == WorkflowConstants.WorkflowPkhPqln)
            return cfg.SlaPkhToPqlnDays;

        if (WorkflowConstants.IsDirectFlow(wf))
            return cfg.SlaPkhToPdvDays;

        // Luồng tiêu chuẩn (pkh_pqln_pdv)
        if (WorkflowConstants.IsSalesDept(sourceCode))
        {
            return string.Equals(targetCode, WorkflowConstants.DeptPdv, StringComparison.OrdinalIgnoreCase)
                ? cfg.SlaPkhToPdvDays
                : cfg.SlaPkhToPqlnDays;
        }

        if (string.Equals(sourceCode, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase))
            return cfg.SlaPqlnToPdvDays;

        return cfg.SlaPkhToPqlnDays;
    }

    /// <summary>Hạn bổ sung và tình trạng hạn của từng chứng từ nợ trong hồ sơ.</summary>
    public static Dictionary<Guid, DebtDueInfo> BuildDueInfos(
        DebtDocument doc,
        KpiConfig cfg,
        IWorkingCalendarService calendar,
        IReadOnlyDictionary<DateOnly, bool> holidays,
        Guid? pqlnDeptId,
        Guid? pdvDeptId,
        DateOnly today)
    {
        var wf = NormalizeWorkflowType(doc.WorkflowType);
        var startUtc = ResolveWorkflowStartUtc(doc, wf);
        var items = doc.DebtItems.ToList();
        var result = new Dictionary<Guid, DebtDueInfo>();

        if (!startUtc.HasValue)
        {
            var reason = DescribeMissingStart(doc, wf);
            foreach (var item in items)
                result[item.Id] = new DebtDueInfo(DebtDueStates.NotStarted, null, 0, reason);
            return result;
        }

        var t0 = ToVnDate(startUtc.Value);
        string SourceOf(DebtItem x) => GetSourceDepartmentCode(x, null, pqlnDeptId);
        bool IsPqlnStage(DebtItem x) => wf == WorkflowConstants.WorkflowStandard && SourceOf(x) == WorkflowConstants.DeptPqln;

        DebtDueInfo Evaluate(DebtItem item, DateOnly start, string? openNote)
        {
            var target = GetTargetDepartmentCode(item, doc.WorkflowType, pqlnDeptId, pdvDeptId);
            var due = calendar.AddWorkingDays(start, ResolveItemSlaDays(cfg, wf, SourceOf(item), target), holidays);

            if (item.IsSupplemented && item.SupplementedAt.HasValue)
            {
                var lateDays = calendar.CountWorkingDaysBetween(due, ToVnDate(item.SupplementedAt.Value), holidays);
                var note = IsItemCompleted(item, doc.WorkflowType, null, pqlnDeptId, pdvDeptId) ? null : "Đã bổ sung, chờ xác nhận";
                return new DebtDueInfo(lateDays > 0 ? DebtDueStates.DoneLate : DebtDueStates.DoneOnTime, due, lateDays, note);
            }

            if (today > due)
                return new DebtDueInfo(DebtDueStates.Overdue, due, calendar.CountWorkingDaysBetween(due, today, holidays), openNote);

            var remaining = calendar.CountWorkingDaysBetween(today, due, holidays);
            return new DebtDueInfo(
                remaining <= DueSoonWorkingDays ? DebtDueStates.DueSoon : DebtDueStates.InTerm, due, remaining, openNote);
        }

        var upstream = items.Where(x => !IsPqlnStage(x)).ToList();
        foreach (var item in upstream)
            result[item.Id] = Evaluate(item, t0, null);

        var pqlnStart = ResolveStageStart(t0, upstream);
        var upstreamConfirmed = upstream.All(x => IsItemCompleted(x, doc.WorkflowType, null, pqlnDeptId, pdvDeptId));
        foreach (var item in items.Where(IsPqlnStage))
        {
            result[item.Id] = pqlnStart.HasValue
                ? Evaluate(item, pqlnStart.Value, upstreamConfirmed ? null : "Hạn có thể đổi nếu trả lại PKH")
                : new DebtDueInfo(DebtDueStates.WaitingPkh, null, 0, DescribeWaitingPkh(upstream, result));
        }
        return result;
    }

    private static string DescribeWaitingPkh(List<DebtItem> upstream, Dictionary<Guid, DebtDueInfo> dueInfos)
    {
        var missing = upstream.Where(x => !x.IsSupplemented || !x.SupplementedAt.HasValue).ToList();
        var worst = missing.Select(x => dueInfos[x.Id]).OrderBy(x => x.SortRank).ThenBy(x => x.DueDate).First();
        var pkhDue = worst.State == DebtDueStates.Overdue
            ? $"PKH {worst.Label.ToLowerInvariant()}"
            : $"Hạn PKH {worst.DueDate:dd/MM/yyyy}";
        return $"Chờ PKH bổ sung ({upstream.Count - missing.Count}/{upstream.Count}) · {pkhDue}";
    }

    private static string DescribeMissingStart(DebtDocument doc, string wf)
    {
        // Hồ sơ đã qua bước lẽ ra phải ghi mốc nhưng thiếu ngày (dữ liệu cũ)
        if (wf == WorkflowConstants.WorkflowPkhPqln)
            return doc.Status is DocumentStatus.PqlnApproved or DocumentStatus.Completed
                ? "Thiếu ngày PQLN hoàn tất xử lý"
                : "Chờ PQLN hoàn tất xử lý";

        return doc.Status is DocumentStatus.PdvEntryPosted or DocumentStatus.PdvEntryApproved
            or DocumentStatus.PdvPendingTransferPkt or DocumentStatus.PktPendingReceive
            or DocumentStatus.PktReceived or DocumentStatus.PktRejected or DocumentStatus.Completed
            ? "Thiếu ngày đi bút toán"
            : WorkflowConstants.IsPgdInternal(wf) ? "Chờ Tác nghiệp đi bút toán" : "Chờ PDV đi bút toán";
    }
}
