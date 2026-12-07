using DebtManagement.Application.Interfaces;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;

namespace DebtManagement.Application.Services;

public class SupReportService : ISupReportService
{
    private readonly IDebtDocumentService _docService;

    public SupReportService(IDebtDocumentService docService)
    {
        _docService = docService;
    }

    public async Task<SupOriginatedDebtReportDto> GetPkhSupReportAsync(Guid currentUserId)
    {
        var docs = await _docService.GetAllAsync(null, null, null, currentUserId);

        var unpaidItems = new List<SupDebtItemReportRow>();
        var paidItems = new List<SupDebtItemReportRow>();

        foreach (var d in docs.Where(x => x.TotalDebtItems > 0))
        {
            var detail = await _docService.GetByIdAsync(d.Id, currentUserId);
            if (detail == null) continue;

            var isDirectPdv = detail.WorkflowType == WorkflowConstants.WorkflowDirectPdv;
            var isPkhPqln = detail.WorkflowType == WorkflowConstants.WorkflowPkhPqln;

            var salesItems = detail.DebtItems
                .Where(i => WorkflowConstants.IsSalesDept(i.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh));

            foreach (var item in salesItems)
            {
                var srcCode = item.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh;
                var targetCode = ResolveTargetDept(item, detail.WorkflowType);
                var isPdvTarget = targetCode == WorkflowConstants.DeptPdv && !isPkhPqln;

                var owedToDept = isPdvTarget ? WorkflowConstants.DeptPdv : WorkflowConstants.DeptPqln;
                var owedToHandler = isPdvTarget
                    ? (detail.PdvReceiverName ?? "Chờ PDV tiếp nhận")
                    : (detail.PqlnReceiverName ?? "Chờ PQLN tiếp nhận");

                var isVerified = isPdvTarget ? item.IsVerifiedByPdv : item.IsVerifiedByPqln;
                var verifiedAt = isPdvTarget ? item.PdvVerifiedAt : item.PqlnVerifiedAt;

                var row = BuildOriginatedRow(
                    detail,
                    item,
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

        var receivedDocs = new List<PqlnReceivedDocumentReportRow>();
        var unpaidOriginated = new List<SupDebtItemReportRow>();
        var paidOriginated = new List<SupDebtItemReportRow>();

        foreach (var d in docs)
        {
            var goesThroughPqln = d.WorkflowType != WorkflowConstants.WorkflowDirectPdv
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

    public async Task<SupPdvFullReportDto> GetPdvSupReportAsync(Guid currentUserId)
    {
        var docs = await _docService.GetAllAsync(null, null, null, currentUserId);

        var pdvDocs = docs.Where(d =>
            d.WorkflowType != WorkflowConstants.WorkflowPkhPqln &&
            d.Status is
                WorkflowConstants.StatusNames.PdvPendingReceive or
                WorkflowConstants.StatusNames.PdvReceived or
                WorkflowConstants.StatusNames.PdvEntryPosted or
                WorkflowConstants.StatusNames.PdvEntryApproved or
                WorkflowConstants.StatusNames.Completed).ToList();

        var summaryRows = new List<PdvDocumentSummaryRow>();
        var allSalesRows = new List<SupDebtItemReportRow>();
        var allPqlnRows = new List<SupDebtItemReportRow>();

        foreach (var d in pdvDocs)
        {
            var detail = await _docService.GetByIdAsync(d.Id, currentUserId);
            if (detail == null) continue;

            var isDirectPdv = detail.WorkflowType == WorkflowConstants.WorkflowDirectPdv;
            var pdvReceiver = detail.PdvReceiverName ?? "Chờ PDV tiếp nhận";

            var salesItemRows = detail.DebtItems
                .Where(i => WorkflowConstants.IsSalesDept(i.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh))
                .Select(item =>
                {
                    var srcCode = item.SourceDepartmentCode ?? detail.OriginDepartmentCode ?? WorkflowConstants.DeptPkh;
                    var targetCode = ResolveTargetDept(item, detail.WorkflowType);
                    var isPdvTarget = targetCode == WorkflowConstants.DeptPdv;
                    var isVerified = isPdvTarget ? item.IsVerifiedByPdv : item.IsVerifiedByPqln;
                    var verifiedAt = isPdvTarget ? item.PdvVerifiedAt : item.PqlnVerifiedAt;
                    var targetDept = isPdvTarget ? WorkflowConstants.DeptPdv : WorkflowConstants.DeptPqln;
                    var targetHandler = isPdvTarget
                        ? pdvReceiver
                        : (detail.PqlnReceiverName ?? "Chờ PQLN tiếp nhận");

                    return BuildOriginatedRow(
                        detail,
                        item,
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
                isDirectPdv ? "— (Chuyển thẳng)" : (detail.PqlnReceiverName ?? "—"),
                pdvReceiver,
                salesTotalQty,
                salesPaidQty,
                salesUnpaidQty,
                pqlnTotalQty,
                pqlnPaidQty,
                pqlnUnpaidQty));
        }

        var orderedSummaries = summaryRows
            .OrderByDescending(x => (x.PkhUnpaidQuantity + x.PqlnUnpaidQuantity) > 0)
            .ThenByDescending(x => x.IssueDate)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var orderedSales = allSalesRows
            .OrderBy(x => x.IsPaid)
            .ThenByDescending(x => x.IsSupplemented)
            .ThenByDescending(x => x.IssueDate)
            .ThenBy(x => x.DocumentNumber)
            .ToList();

        var orderedPqln = allPqlnRows
            .OrderBy(x => x.IsPaid)
            .ThenByDescending(x => x.IsSupplemented)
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

    private static string ResolveTargetDept(DebtItemDto item, string workflowType)
    {
        if (workflowType == WorkflowConstants.WorkflowDirectPdv)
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
            isPaid);
    }

    private static SupOriginatedDebtReportDto BuildOriginatedReport(
        string deptCode,
        List<SupDebtItemReportRow> unpaidItems,
        List<SupDebtItemReportRow> paidItems)
    {
        var orderedUnpaid = unpaidItems
            .OrderByDescending(x => x.IsSupplemented)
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