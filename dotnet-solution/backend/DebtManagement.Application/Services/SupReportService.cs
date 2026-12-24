using DebtManagement.Application.Interfaces;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;

namespace DebtManagement.Application.Services;

public class SupReportService : ISupReportService
{
    private static readonly DebtDueInfo UnknownDue = new(DebtDueStates.NotStarted, null, 0, null);

    private readonly IDebtDocumentService _docService;
    private readonly IKpiRepository _kpiRepo;
    private readonly IWorkingCalendarService _calendar;
    private readonly IDepartmentRepository _departments;

    public SupReportService(
        IDebtDocumentService docService,
        IKpiRepository kpiRepo,
        IWorkingCalendarService calendar,
        IDepartmentRepository departments)
    {
        _docService = docService;
        _kpiRepo = kpiRepo;
        _calendar = calendar;
        _departments = departments;
    }

    /// <summary>
    /// Hạn của từng chứng từ, tính trên hồ sơ đầy đủ: PDV không xem được chứng từ PKH nợ PQLN,
    /// nhưng hạn của PQLN lại phụ thuộc vào các chứng từ đó.
    /// </summary>
    private async Task<Dictionary<Guid, DebtDueInfo>> LoadDueInfosAsync(IEnumerable<DebtDocumentDto> docs)
    {
        var ids = docs.Where(x => x.TotalDebtItems > 0).Select(x => x.Id).ToList();
        var result = new Dictionary<Guid, DebtDueInfo>();
        if (ids.Count == 0) return result;

        var cfg = await _kpiRepo.GetOrCreateConfigAsync();
        var holidays = (await _kpiRepo.GetHolidaysAsync()).ToDictionary(x => x.HolidayDate, x => x.IsWorkingDay);
        var pqln = await _departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdv = await _departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var today = DebtItemSlaCalculator.ToVnDate(DateTime.UtcNow);

        foreach (var doc in await _kpiRepo.GetDocumentsByIdsAsync(ids))
        {
            foreach (var (itemId, due) in DebtItemSlaCalculator.BuildDueInfos(
                         doc, cfg, _calendar, holidays, pqln?.Id, pdv?.Id, today))
                result[itemId] = due;
        }
        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, DebtDueInfo>> GetVisibleDueInfosAsync(
        IReadOnlyCollection<Guid> documentIds, Guid currentUserId)
    {
        var wanted = documentIds.ToHashSet();
        var docs = (await _docService.GetAllAsync(null, null, null, currentUserId)).Where(x => wanted.Contains(x.Id)).ToList();
        var dueInfos = await LoadDueInfosAsync(docs);
        return docs.SelectMany(x => x.DebtItemPreviews ?? [])
            .Where(x => dueInfos.ContainsKey(x.ItemId))
            .ToDictionary(x => x.ItemId, x => dueInfos[x.ItemId]);
    }

    public async Task<SupOriginatedDebtReportDto> GetPkhSupReportAsync(Guid currentUserId)
    {
        var docs = await _docService.GetAllAsync(null, null, null, currentUserId);
        var dueInfos = await LoadDueInfosAsync(docs);

        var unpaidItems = new List<SupDebtItemReportRow>();
        var paidItems = new List<SupDebtItemReportRow>();

        foreach (var d in docs.Where(x => x.TotalDebtItems > 0))
        {
            var detail = await _docService.GetByIdAsync(d.Id, currentUserId);
            if (detail == null) continue;

            var isPkhPqln = detail.WorkflowType == WorkflowConstants.WorkflowPkhPqln;

            var salesItems = detail.DebtItems
                .Where(i => WorkflowConstants.IsSalesDept(i.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh));

            foreach (var item in salesItems)
            {
                var srcCode = item.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh;
                var targetCode = ResolveTargetDept(item, detail.WorkflowType);
                var isPdvTarget = targetCode == WorkflowConstants.DeptPdv && !isPkhPqln;

                var owedToDept = isPdvTarget ? PdvStageUnit(detail.WorkflowType) : WorkflowConstants.DeptPqln;
                var owedToHandler = isPdvTarget
                    ? (detail.PdvReceiverName ?? $"Chờ {owedToDept} tiếp nhận")
                    : (detail.PqlnReceiverName ?? "Chờ PQLN tiếp nhận");

                var isVerified = isPdvTarget ? item.IsVerifiedByPdv : item.IsVerifiedByPqln;
                var verifiedAt = isPdvTarget ? item.PdvVerifiedAt : item.PqlnVerifiedAt;

                var row = BuildOriginatedRow(
                    detail,
                    item,
                    dueInfos,
                    srcCode,
                    detail.CreatedByUserName ?? "—",
                    owedToDept,
                    owedToHandler,
                    isVerified,
                    verifiedAt);

                if (row.IsPaid)
                    paidItems.Add(row);
                else
                    unpaidItems.Add(row);
            }
        }

        var reportDept = docs.Select(x => x.OriginDepartmentCode).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                         ?? WorkflowConstants.DeptPkh;
        return BuildOriginatedReport(reportDept, unpaidItems, paidItems);
    }

    public async Task<SupPqlnFullReportDto> GetPqlnSupReportAsync(Guid currentUserId)
    {
        var docs = await _docService.GetAllAsync(null, null, null, currentUserId);
        var dueInfos = await LoadDueInfosAsync(docs);

        var receivedDocs = new List<PqlnReceivedDocumentReportRow>();
        var unpaidOriginated = new List<SupDebtItemReportRow>();
        var paidOriginated = new List<SupDebtItemReportRow>();

        foreach (var d in docs)
        {
            var goesThroughPqln = !WorkflowConstants.IsDirectFlow(d.WorkflowType)
                                  && d.Status != WorkflowConstants.StatusNames.PkhPendingSup;

            if (!goesThroughPqln && d.TotalDebtItems == 0)
                continue;

            var detail = await _docService.GetByIdAsync(d.Id, currentUserId);
            if (detail == null) continue;

            if (goesThroughPqln)
            {
                var salesItems = detail.DebtItems
                    .Where(i => WorkflowConstants.IsSalesDept(i.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh))
                    .ToList();

                if (salesItems.Count > 0)
                {
                    var itemRows = salesItems
                        .Select(item =>
                        {
                            var srcCode = item.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh;
                            return BuildOriginatedRow(
                                detail,
                                item,
                                dueInfos,
                                srcCode,
                                detail.CreatedByUserName ?? "—",
                                WorkflowConstants.DeptPqln,
                                detail.PqlnReceiverName ?? "Chờ PQLN tiếp nhận",
                                item.IsVerifiedByPqln,
                                item.PqlnVerifiedAt);
                        })
                        .ToList();

                    var totalQty = itemRows.Sum(x => x.Quantity);
                    var paidQty = itemRows.Where(x => x.IsPaid).Sum(x => x.Quantity);
                    var unpaidQty = totalQty - paidQty;

                    receivedDocs.Add(new PqlnReceivedDocumentReportRow(
                        detail.Id,
                        detail.DocumentNumber,
                        detail.CustomerName,
                        detail.CustomerCif,
                        detail.CustomerType,
                        detail.WorkflowType,
                        detail.Status,
                        detail.IssueDate,
                        detail.CreatedByUserName ?? "—",
                        detail.PqlnReceiverName ?? "Chờ tiếp nhận",
                        itemRows.Count,
                        totalQty,
                        paidQty,
                        unpaidQty,
                        itemRows));
                }
            }

            if (detail.WorkflowType == WorkflowConstants.WorkflowStandard)
            {
                var pqlnItems = detail.DebtItems
                    .Where(i => i.SourceDepartmentCode == WorkflowConstants.DeptPqln);

                foreach (var item in pqlnItems)
                {
                    var row = BuildOriginatedRow(
                        detail,
                        item,
                        dueInfos,
                        WorkflowConstants.DeptPqln,
                        detail.PqlnReceiverName ?? "Chưa phân công PQLN",
                        WorkflowConstants.DeptPdv,
                        detail.PdvReceiverName ?? "Chờ PDV tiếp nhận",
                        item.IsVerifiedByPdv,
                        item.PdvVerifiedAt);

                    if (row.IsPaid)
                        paidOriginated.Add(row);
                    else
                        unpaidOriginated.Add(row);
                }
            }
        }

        var orderedReceivedDocs = receivedDocs
            .OrderByDescending(x => x.UnpaidPkhQuantity > 0)
            .ThenBy(x => x.Items.Where(i => !i.IsPaid).Select(DueSortKey).DefaultIfEmpty(PaidSortKey).Min())
            .ThenByDescending(x => x.IssueDate)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var receivedReport = new PqlnReceivedReportDto(
            orderedReceivedDocs.Count,
            orderedReceivedDocs.Sum(x => x.TotalPkhItems),
            orderedReceivedDocs.Sum(x => x.TotalPkhQuantity),
            orderedReceivedDocs.Sum(x => x.PaidPkhQuantity),
            orderedReceivedDocs.Sum(x => x.UnpaidPkhQuantity),
            orderedReceivedDocs);

        var originatedReport = BuildOriginatedReport(
            WorkflowConstants.DeptPqln,
            unpaidOriginated,
            paidOriginated);

        return new SupPqlnFullReportDto(receivedReport, originatedReport);
    }

    public Task<SupPdvFullReportDto> GetPdvSupReportAsync(Guid currentUserId)
        => BuildReceiverReportAsync(currentUserId, pgdInternal: false);

    public Task<SupPdvFullReportDto> GetPgdCounterSupReportAsync(Guid currentUserId, string? pgdCode = null)
        => BuildReceiverReportAsync(currentUserId, pgdInternal: true, pgdCode);

    // Hồ sơ ở bên tiếp nhận: phòng PDV, hoặc bộ phận Tác nghiệp của PGD (luồng nội bộ).
    private async Task<SupPdvFullReportDto> BuildReceiverReportAsync(Guid currentUserId, bool pgdInternal, string? pgdCode = null)
    {
        var docs = await _docService.GetAllAsync(null, null, null, currentUserId);
        var dueInfos = await LoadDueInfosAsync(docs);

        var pdvDocs = docs.Where(d =>
            d.WorkflowType != WorkflowConstants.WorkflowPkhPqln &&
            WorkflowConstants.IsPgdInternal(d.WorkflowType) == pgdInternal &&
            (pgdCode == null || string.Equals(d.OriginDepartmentCode, pgdCode, StringComparison.OrdinalIgnoreCase)) &&
            d.Status is
                WorkflowConstants.StatusNames.PdvPendingReceive or
                WorkflowConstants.StatusNames.PdvReceived or
                WorkflowConstants.StatusNames.PdvEntryPosted or
                WorkflowConstants.StatusNames.PdvEntryApproved or
                WorkflowConstants.StatusNames.PdvPendingTransferPkt or
                WorkflowConstants.StatusNames.PktPendingReceive or
                WorkflowConstants.StatusNames.PktReceived or
                WorkflowConstants.StatusNames.PktRejected or
                WorkflowConstants.StatusNames.Completed).ToList();

        var summaryRows = new List<PdvDocumentSummaryRow>();
        var allSalesRows = new List<SupDebtItemReportRow>();
        var allPqlnRows = new List<SupDebtItemReportRow>();

        foreach (var d in pdvDocs)
        {
            var detail = await _docService.GetByIdAsync(d.Id, currentUserId);
            if (detail == null) continue;

            var isDirectPdv = WorkflowConstants.IsDirectFlow(detail.WorkflowType);
            var pdvReceiver = detail.PdvReceiverName ?? $"Chờ {PdvStageUnit(detail.WorkflowType)} tiếp nhận";

            var salesItemRows = detail.DebtItems
                .Where(i => WorkflowConstants.IsSalesDept(i.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh))
                .Select(item =>
                {
                    var srcCode = item.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh;
                    var targetCode = ResolveTargetDept(item, detail.WorkflowType);
                    var isPdvTarget = targetCode == WorkflowConstants.DeptPdv;
                    var isVerified = isPdvTarget ? item.IsVerifiedByPdv : item.IsVerifiedByPqln;
                    var verifiedAt = isPdvTarget ? item.PdvVerifiedAt : item.PqlnVerifiedAt;
                    var targetDept = isPdvTarget ? PdvStageUnit(detail.WorkflowType) : WorkflowConstants.DeptPqln;
                    var targetHandler = isPdvTarget
                        ? pdvReceiver
                        : (detail.PqlnReceiverName ?? "Chờ PQLN tiếp nhận");

                    return BuildOriginatedRow(
                        detail,
                        item,
                        dueInfos,
                        srcCode,
                        detail.CreatedByUserName ?? "—",
                        targetDept,
                        targetHandler,
                        isVerified,
                        verifiedAt);
                })
                .ToList();

            var pqlnItemRows = detail.DebtItems
                .Where(i => i.SourceDepartmentCode == WorkflowConstants.DeptPqln)
                .Select(item => BuildOriginatedRow(
                    detail,
                    item,
                    dueInfos,
                    WorkflowConstants.DeptPqln,
                    detail.PqlnReceiverName ?? "Chưa phân công PQLN",
                    WorkflowConstants.DeptPdv,
                    pdvReceiver,
                    item.IsVerifiedByPdv,
                    item.PdvVerifiedAt))
                .ToList();

            allSalesRows.AddRange(salesItemRows);
            allPqlnRows.AddRange(pqlnItemRows);

            var salesTotalQty = salesItemRows.Sum(x => x.Quantity);
            var salesPaidQty = salesItemRows.Where(x => x.IsPaid).Sum(x => x.Quantity);
            var salesUnpaidQty = salesTotalQty - salesPaidQty;

            var pqlnTotalQty = pqlnItemRows.Sum(x => x.Quantity);
            var pqlnPaidQty = pqlnItemRows.Where(x => x.IsPaid).Sum(x => x.Quantity);
            var pqlnUnpaidQty = pqlnTotalQty - pqlnPaidQty;

            var creatorDisplay = !string.IsNullOrWhiteSpace(detail.OriginDepartmentCode)
                ? $"{detail.CreatedByUserName ?? "—"} ({detail.OriginDepartmentCode})"
                : (detail.CreatedByUserName ?? "—");

            summaryRows.Add(new PdvDocumentSummaryRow(
                detail.Id,
                detail.DocumentNumber,
                detail.CustomerName,
                detail.CustomerCif,
                detail.CustomerType,
                detail.WorkflowType,
                detail.Status,
                detail.IssueDate,
                creatorDisplay,
                pgdInternal ? "—" : isDirectPdv ? "— (Chuyển thẳng)" : (detail.PqlnReceiverName ?? "—"),
                pdvReceiver,
                salesTotalQty,
                salesPaidQty,
                salesUnpaidQty,
                pqlnTotalQty,
                pqlnPaidQty,
                pqlnUnpaidQty));
        }

        var unpaidByDoc = allSalesRows.Concat(allPqlnRows).Where(x => !x.IsPaid).ToLookup(x => x.DocumentId);
        var orderedSummaries = summaryRows
            .OrderByDescending(x => (x.PkhUnpaidQuantity + x.PqlnUnpaidQuantity) > 0)
            .ThenBy(x => unpaidByDoc[x.DocumentId].Select(DueSortKey).DefaultIfEmpty(PaidSortKey).Min())
            .ThenByDescending(x => x.IssueDate)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var orderedSales = allSalesRows
            .OrderBy(x => x.IsPaid)
            .ThenBy(DueSortKey)
            .ThenByDescending(x => x.IssueDate)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var orderedPqln = allPqlnRows
            .OrderBy(x => x.IsPaid)
            .ThenBy(DueSortKey)
            .ThenByDescending(x => x.IssueDate)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var docsWithUnpaid = orderedSummaries.Count(x => (x.PkhUnpaidQuantity + x.PqlnUnpaidQuantity) > 0);

        return new SupPdvFullReportDto(
            orderedSummaries.Count,
            docsWithUnpaid,
            orderedSummaries.Count - docsWithUnpaid,
            orderedSales.Sum(x => x.Quantity),
            orderedSales.Where(x => x.IsPaid).Sum(x => x.Quantity),
            orderedSales.Where(x => !x.IsPaid).Sum(x => x.Quantity),
            orderedPqln.Sum(x => x.Quantity),
            orderedPqln.Where(x => x.IsPaid).Sum(x => x.Quantity),
            orderedPqln.Where(x => !x.IsPaid).Sum(x => x.Quantity),
            orderedSummaries,
            orderedSales,
            orderedPqln);
    }

    // Quá hạn lâu nhất lên đầu; chưa có hạn xếp sau; đã bổ sung xếp cuối
    private static (int Rank, DateOnly Due) DueSortKey(SupDebtItemReportRow x)
        => (x.Due.SortRank, x.Due.SortRank < 3 ? x.Due.DueDate ?? DateOnly.MaxValue : DateOnly.MaxValue);

    private static readonly (int Rank, DateOnly Due) PaidSortKey = (9, DateOnly.MaxValue);

    private static string PdvStageUnit(string workflowType)
        => WorkflowConstants.IsPgdInternal(workflowType) ? WorkflowConstants.CounterUnitName : WorkflowConstants.DeptPdv;

    private static string ResolveTargetDept(DebtItemDto item, string workflowType)
    {
        if (WorkflowConstants.IsDirectFlow(workflowType))
            return WorkflowConstants.DeptPdv;
        if (workflowType == WorkflowConstants.WorkflowPkhPqln)
            return WorkflowConstants.DeptPqln;
        if (!string.IsNullOrWhiteSpace(item.TargetDepartmentCode))
            return item.TargetDepartmentCode.Trim().ToUpperInvariant();
        if (string.Equals(item.SourceDepartmentCode, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase))
            return WorkflowConstants.DeptPdv;
        return WorkflowConstants.DeptPqln;
    }

    private static SupDebtItemReportRow BuildOriginatedRow(
        DebtDocumentDetailDto detail,
        DebtItemDto item,
        Dictionary<Guid, DebtDueInfo> dueInfos,
        string sourceDept,
        string createdByName,
        string owedToDept,
        string owedToHandler,
        bool isVerified,
        DateTime? verifiedAt)
    {
        var isPaid = item.IsSupplemented && isVerified;
        var qty = Math.Max(1, item.Quantity);

        return new SupDebtItemReportRow(
            detail.Id,
            detail.DocumentNumber,
            detail.CustomerName,
            detail.CustomerCif,
            detail.CustomerType,
            detail.WorkflowType,
            detail.Status,
            detail.IssueDate,
            item.Id,
            item.ItemName,
            qty,
            sourceDept,
            createdByName,
            owedToDept,
            owedToHandler,
            item.IsSupplemented,
            item.SupplementedAt,
            isVerified,
            verifiedAt,
            isPaid,
            dueInfos.GetValueOrDefault(item.Id, UnknownDue));
    }

    private static SupOriginatedDebtReportDto BuildOriginatedReport(
        string deptCode,
        List<SupDebtItemReportRow> unpaidItems,
        List<SupDebtItemReportRow> paidItems)
    {
        var orderedUnpaid = unpaidItems
            .OrderBy(DueSortKey)
            .ThenByDescending(x => x.IssueDate)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var orderedPaid = paidItems
            .OrderByDescending(x => x.VerifiedAt)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var pendingVerify = orderedUnpaid.Where(x => x.IsSupplemented).ToList();
        var notSupplemented = orderedUnpaid.Where(x => !x.IsSupplemented).ToList();

        return new SupOriginatedDebtReportDto(
            deptCode,
            orderedUnpaid.Count + orderedPaid.Count,
            orderedUnpaid.Sum(x => x.Quantity) + orderedPaid.Sum(x => x.Quantity),
            orderedPaid.Count,
            orderedPaid.Sum(x => x.Quantity),
            pendingVerify.Count,
            pendingVerify.Sum(x => x.Quantity),
            notSupplemented.Count,
            notSupplemented.Sum(x => x.Quantity),
            orderedUnpaid,
            orderedPaid);
    }
}