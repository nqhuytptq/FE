using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using static DebtManagement.Application.Services.DebtDocumentRules;

namespace DebtManagement.Application.Services;

public class KpiCalculationService(
    IKpiRepository kpiRepo,
    IWorkingCalendarService calendar,
    IUserRepository users,
    IDepartmentRepository departments) : IKpiCalculationService
{
    private static readonly (string Code, string Name)[] TrackedDepartments =
    [
        (WorkflowConstants.DeptKhdn, "Phòng Khách hàng Doanh nghiệp"),
        (WorkflowConstants.DeptKhbl, "Phòng Khách hàng Bán lẻ"),
        (WorkflowConstants.DeptPgdLlq, "PGD Lạc Long Quân"),
        (WorkflowConstants.DeptPgdCd, "PGD Cửa Đông"),
        (WorkflowConstants.DeptPqln, "Phòng Quản lý nợ"),
        (WorkflowConstants.DeptPdv, "Phòng Dịch vụ khách hàng")
    ];
    public byte[] ExportDepartmentDetailExcel(
        string departmentCode,
        string departmentName,
        string periodLabel,
        string summaryTimePhrase,
        KpiConfigDto? config,
        IReadOnlyList<(int Year, int Month, string Status, DepartmentKpiScoreDto Score)> monthlyScores,
        IReadOnlyList<(int Year, int Month, KpiViolationItemDto Violation)> violations)
    {
        var isMultiMonth = monthlyScores.Count > 1;
        var maxCountPenalty = config?.MonthlyMaxCountPenalty ?? 0.25m;
        var delayRate = config?.DelayPenaltyRate ?? 0.01m;
        var delayCycle = config?.DelayCycleDays ?? 5;
        var rounding = config?.DelayRoundingMode ?? "Linear";

        var roundingDesc = rounding switch
        {
            "Floor" => $"Block {delayCycle} ngày làm tròn xuống x {delayRate:0.####} điểm",
            "Ceiling" => $"Block {delayCycle} ngày làm tròn lên x {delayRate:0.####} điểm",
            _ => $"Tuyến tính: (Số ngày trễ / {delayCycle}) x {delayRate:0.####} điểm"
        };

        var activeViolations = violations.Where(x => !x.Violation.IsExcluded).ToList();
        var excludedViolations = violations.Where(x => x.Violation.IsExcluded).ToList();

        var totalCountPenalty = monthlyScores.Sum(x => x.Score.CountPenalty);
        var totalDelayPenalty = monthlyScores.Sum(x => x.Score.DelayPenalty);
        var grandTotalPenalty = monthlyScores.Sum(x => x.Score.TotalPenalty);

        // =========================================================
        // SHEET 1: TỔNG HỢP ĐIỂM TRỪ KPI CỦA PHÒNG
        // =========================================================
        var summaryRows = new List<string[]>
        {
            new[] { $"BẢNG KÊ CHI TIẾT TÍNH ĐIỂM TRỪ KPI - {departmentName.ToUpper()} ({departmentCode})" },
            new[] { $"Kỳ đánh giá: {periodLabel}" },
            Array.Empty<string>(),
            new[] { "1. SỐ ĐIỂM TRỪ THEO SỐ LƯỢNG CHỨNG TỪ NỢ" },
            new[] { "Kỳ tháng", "Số ngày làm việc", "Số ngày phát sinh nợ", "Các ngày phát sinh nợ cụ thể", "Công thức áp dụng", "Điểm trừ" }
        };

        foreach (var m in monthlyScores)
        {
            var statusLabel = m.Status == "Finalized" ? "Đã chốt" : "Bản nháp";
            var lateDatesText = m.Score.LateDates is { Count: > 0 }
                ? string.Join(", ", m.Score.LateDates.OrderBy(d => d).Select(d => d.ToString("dd/MM/yyyy")))
                : (m.Score.DistinctLateDays == 0
                    ? "Không phát sinh ngày nợ"
                    : $"Có {m.Score.DistinctLateDays} ngày làm việc phát sinh nợ");

            var formulaText = m.Score.WorkingDaysInMonth > 0
                ? $"({m.Score.DistinctLateDays} / {m.Score.WorkingDaysInMonth}) x {maxCountPenalty:0.####}"
                : "-";

            summaryRows.Add(
            [
                $"Tháng {m.Month:D2}/{m.Year} ({statusLabel})",
                m.Score.WorkingDaysInMonth.ToString(),
                m.Score.DistinctLateDays.ToString(),
                lateDatesText,
                formulaText,
                (-m.Score.CountPenalty).ToString("0.####")
            ]);
        }

        if (isMultiMonth)
        {
            summaryRows.Add(
            [
                "Tổng cộng",
                monthlyScores.Sum(x => x.Score.WorkingDaysInMonth).ToString(),
                monthlyScores.Sum(x => x.Score.DistinctLateDays).ToString(),
                $"Cộng dồn {monthlyScores.Count} kỳ",
                "-",
                (-totalCountPenalty).ToString("0.####")
            ]);
        }

        summaryRows.Add(Array.Empty<string>());
        summaryRows.Add([$"2. KẾT LUẬN TỔNG HỢP ĐIỂM TRỪ ({summaryTimePhrase.ToUpper()})"]);
        summaryRows.Add(["Chỉ tiêu đánh giá", "Điểm trừ"]);
        summaryRows.Add(["Số điểm trừ theo số lượng chứng từ nợ (Mục II.1)", (-totalCountPenalty).ToString("0.####")]);
        summaryRows.Add(["Số điểm trừ theo thời gian nợ chứng từ (Mục II.2)", (-totalDelayPenalty).ToString("0.####")]);
        summaryRows.Add(["TỔNG ĐIỂM TRỪ KPI PHÒNG", (-grandTotalPenalty).ToString("0.####")]);

        // =========================================================
        // SHEET 2: DANH SÁCH CHI TIẾT CHỨNG TỪ NỢ
        // =========================================================
        var detailRows = new List<string[]>
        {
            new[] { $"CHI TIẾT CHỨNG TỪ NỢ TÍNH ĐIỂM TRỪ KPI - {departmentName.ToUpper()} ({periodLabel})" },
            new[] { $"Quy tắc tính điểm trừ thời gian nợ: {roundingDesc}" },
            Array.Empty<string>(),
            new[]
            {
                "STT", "Kỳ", "Số văn bản", "Khách hàng", "Chứng từ nợ", "Chiều nợ / Quy lỗi",
                "Luồng xử lý", "Cán bộ phụ trách", "Cán bộ lập HS (PKH)",
                "Ngày bắt đầu SLA", "Hạn SLA", "Ngày hoàn tất",
                "PKH giữ (ngày)", "PQLN giữ (ngày)", "PDV giữ (ngày)",
                "Số ngày trễ (ngày LV)", "Điểm trừ", "Chuyển kỳ trước",
                "Phòng gợi ý", "Phòng chịu lỗi", "Ghi chú đối soát"
            }
        };

        if (activeViolations.Count == 0)
        {
            detailRows.Add(["", "", "Không có chứng từ nào nộp muộn bị tính điểm trừ trong kỳ này."]);
        }
        else
        {
            int stt = 1;
            foreach (var item in activeViolations)
            {
                var v = item.Violation;
                var (cleanItemName, owedToDept) = ParseViolationItemLabel(v);
                var (primaryOfficer, pkhCreator) = SplitOfficerInfo(v.OfficerName);

                var flowDirection = string.IsNullOrWhiteSpace(owedToDept)
                    ? "-"
                    : (v.FinalDepartmentCode != owedToDept
                        ? $"{v.FinalDepartmentCode} -> {owedToDept}"
                        : $"Nợ {owedToDept}");

                detailRows.Add(
                [
                    (stt++).ToString(),
                    $"{item.Month:D2}/{item.Year}",
                    v.DocumentNumber,
                    v.CustomerName,
                    cleanItemName,
                    flowDirection,
                    FormatWorkflowLabel(v.WorkflowType),
                    primaryOfficer ?? "Chưa xác định",
                    pkhCreator ?? "-",
                    v.IssueDate.ToString("dd/MM/yyyy"),
                    v.SlaDueDate.ToString("dd/MM/yyyy"),
                    v.ActualCompletedDate?.ToString("dd/MM/yyyy") ?? (v.DebtItemId == null ? "Chưa bàn giao" : "Chưa xong"),
                    v.PkhDays.ToString(),
                    v.WorkflowType == WorkflowConstants.WorkflowDirectPdv ? "-" : v.PqlnDays.ToString(),
                    v.PdvDays.ToString(),
                    v.DelayWorkingDays.ToString(),
                    (-v.CalculatedDelayPenalty).ToString("0.####"),
                    v.IsCarriedOver ? "Có" : "Không",
                    v.AutoSuggestedDepartmentCode,
                    v.FinalDepartmentCode,
                    v.AdminNote ?? ""
                ]);
            }

            detailRows.Add(
            [
                "", "",
                $"Tổng cộng ({activeViolations.Count} chứng từ nộp muộn)",
                "", "", "", "", "", "", "", "", "", "", "", "",
                activeViolations.Sum(x => x.Violation.DelayWorkingDays).ToString(),
                (-totalDelayPenalty).ToString("0.####"),
                "", "", "", ""
            ]);
        }

        if (excludedViolations.Count > 0)
        {
            detailRows.Add(Array.Empty<string>());
            detailRows.Add(["DANH SÁCH CHỨNG TỪ ĐƯỢC LOẠI TRỪ (KHÔNG TÍNH KPI)"]);
            detailRows.Add(["STT", "Kỳ", "Số văn bản", "Khách hàng", "Chứng từ nợ", "Hạn SLA", "Số ngày trễ", "Cán bộ liên quan", "Lý do loại trừ"]);

            int exStt = 1;
            foreach (var item in excludedViolations)
            {
                var v = item.Violation;
                detailRows.Add(
                [
                    (exStt++).ToString(),
                    $"{item.Month:D2}/{item.Year}",
                    v.DocumentNumber,
                    v.CustomerName,
                    v.ItemName,
                    v.SlaDueDate.ToString("dd/MM/yyyy"),
                    v.DelayWorkingDays.ToString(),
                    v.OfficerName ?? "-",
                    v.AdminNote ?? ""
                ]);
            }
        }

        return SimpleXlsxExporter.BuildWorkbook(
        [
            ("TongHop_DiemKPI", summaryRows),
            ("ChiTiet_ChungTuNo", detailRows)
        ]);
    }

    private static (string CleanItemName, string? OwedToDept) ParseViolationItemLabel(KpiViolationItemDto v)
    {
        if (v.DebtItemId == null)
            return (v.ItemName, "PKT");

        const string marker = " (Nợ ";
        var idx = v.ItemName.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx > 0 && v.ItemName.EndsWith(")"))
        {
            return (v.ItemName[..idx].Trim(), v.ItemName[(idx + marker.Length)..^1].Trim());
        }

        return (v.ItemName, null);
    }

    private static (string? Primary, string? PkhCreator) SplitOfficerInfo(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return (null, null);

        const string separator = " · Hồ sơ PKH: ";
        var idx = raw.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            return (raw[..idx].Trim(), raw[(idx + separator.Length)..].Trim());
        }

        return (raw.Trim(), null);
    }

    private static string FormatWorkflowLabel(string workflowType) => workflowType switch
    {
        "pkh_pqln_pdv" => "PKH -> PQLN -> PDV",
        "pkh_pdv" => "PKH -> PDV (Thẳng)",
        "pkh_pqln" => "PKH -> PQLN",
        "pkh_pqln_pdv_pkt" => "PKH -> PQLN -> PDV -> PKT",
        _ => workflowType
    };
    private static IEnumerable<(string Code, string Name)> GetEffectiveDepartments(IEnumerable<KpiViolationItem> violations)
    {
        var list = TrackedDepartments.ToList();
        if (violations.Any(v => string.Equals(v.FinalDepartmentCode, WorkflowConstants.DeptPkh, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add((WorkflowConstants.DeptPkh, "Phòng Khách hàng (Lịch sử)"));
        }
        return list;
    }

    private async Task EnsureAdminAsync(Guid userId)
    {
        var user = await users.GetByIdAsync(userId)
            ?? throw new UnauthorizedAccessException("Tài khoản không tồn tại");
        var dept = user.DepartmentId.HasValue
            ? await departments.GetByIdAsync(user.DepartmentId.Value)
            : null;

        if (!WorkflowConstants.IsGlobalViewer(user.Role, dept?.Code))
            throw new UnauthorizedAccessException("Chỉ Quản trị viên (Admin) hoặc Phòng Kế toán (PKT) mới được thực hiện thao tác này");
    }

    private static DateOnly ToVnDate(DateTime dt)
    {
        var vn = dt.Kind == DateTimeKind.Local ? dt.ToUniversalTime().AddHours(7) : dt.AddHours(7);
        return DateOnly.FromDateTime(vn);
    }

    private async Task<Dictionary<DateOnly, bool>> LoadHolidayMapAsync()
    {
        var holidays = await kpiRepo.GetHolidaysAsync();
        return holidays.ToDictionary(x => x.HolidayDate, x => x.IsWorkingDay);
    }

    public async Task<KpiConfigDto> GetConfigAsync()
        => MapConfig(await kpiRepo.GetOrCreateConfigAsync());

    public async Task<KpiConfigDto> UpdateConfigAsync(UpdateKpiConfigRequest r, Guid adminUserId)
    {
        await EnsureAdminAsync(adminUserId);
        if (r.DelayCycleDays <= 0) throw new InvalidOperationException("Chu kỳ ngày phải > 0");
        if (r.SlaPkhToPqlnDays <= 0 || r.SlaPkhToPdvDays <= 0 || r.SlaPqlnToPdvDays <= 0 || r.SlaPdvToPktDays <= 0)
            throw new InvalidOperationException("Số ngày SLA phải > 0");

        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        cfg.EffectiveFrom = r.EffectiveFrom;
        cfg.MonthlyMaxCountPenalty = r.MonthlyMaxCountPenalty;
        cfg.DelayPenaltyRate = r.DelayPenaltyRate;
        cfg.DelayCycleDays = r.DelayCycleDays;
        cfg.DelayRoundingMode = r.DelayRoundingMode is "Floor" or "Ceiling" ? r.DelayRoundingMode : "Linear";
        cfg.CompletionMilestoneType = r.CompletionMilestoneType == "EntryPostedAt" ? "EntryPostedAt" : "CompletedAt";

        cfg.SlaPkhToPqlnDays = r.SlaPkhToPqlnDays;
        cfg.SlaPkhToPdvDays = r.SlaPkhToPdvDays;
        cfg.SlaPqlnToPdvDays = r.SlaPqlnToPdvDays;
        cfg.SlaPdvToPktDays = r.SlaPdvToPktDays;

        // Đồng bộ các trường cũ để tương thích ngược
        cfg.SlaPkhDays = r.SlaPkhToPqlnDays;
        cfg.SlaPqlnDays = r.SlaPqlnToPdvDays;
        cfg.SlaPdvDays = r.SlaPdvToPktDays;
        cfg.DirectPdvTotalSlaDays = r.SlaPkhToPdvDays;
        cfg.UpdatedAt = DateTime.UtcNow;

        await kpiRepo.SaveConfigAsync(cfg);
        return MapConfig(cfg);
    }

    public async Task<KpiPeriodDetailDto?> GetPeriodAsync(int year, int month)
    {
        var period = await kpiRepo.GetPeriodAsync(year, month);
        if (period == null) return null;
        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        return await BuildPeriodDtoAsync(period, cfg);
    }

    public async Task<KpiPeriodDetailDto> CalculateOrRefreshPeriodAsync(int year, int month, Guid adminUserId)
    {
        await EnsureAdminAsync(adminUserId);

        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        var holidayMap = await LoadHolidayMapAsync();
        var existingPeriod = await kpiRepo.GetPeriodAsync(year, month);

        if (existingPeriod?.Status == "Finalized")
            throw new InvalidOperationException($"Kỳ {month:D2}/{year} đã chốt. Vui lòng mở lại kỳ trước khi tính toán lại.");

        var preservedOverrides = existingPeriod?.Violations
            .ToDictionary(
                v => (v.DebtDocumentId, v.DebtItemId),
                v => (v.OverrideDepartmentCode, v.IsExcluded, v.AdminNote))
            ?? new();

        var pqlnDept = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdvDept = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var pqlnDeptId = pqlnDept?.Id;
        var pdvDeptId = pdvDept?.Id;

        var deptCodeCache = new Dictionary<Guid, string?>();
        async Task<string?> GetDeptCodeAsync(Guid? deptId)
        {
            if (!deptId.HasValue || deptId.Value == Guid.Empty) return null;
            if (deptCodeCache.TryGetValue(deptId.Value, out var cached)) return cached;
            var dept = await departments.GetByIdAsync(deptId.Value);
            var code = dept?.Code?.Trim().ToUpperInvariant();
            deptCodeCache[deptId.Value] = code;
            return code;
        }

        var userDeptCodeCache = new Dictionary<Guid, string?>();
        async Task<string?> GetUserDeptCodeAsync(Guid? userId)
        {
            if (!userId.HasValue || userId.Value == Guid.Empty) return null;
            if (userDeptCodeCache.TryGetValue(userId.Value, out var cached)) return cached;
            var u = await users.GetByIdAsync(userId.Value);
            var code = u?.Department?.Code?.Trim().ToUpperInvariant()
                       ?? await GetDeptCodeAsync(u?.DepartmentId);
            userDeptCodeCache[userId.Value] = code;
            return code;
        }

        static bool IsSpecificSalesCode(string? code)
            => !string.IsNullOrWhiteSpace(code)
               && WorkflowConstants.IsSalesDept(code)
               && !string.Equals(code.Trim(), WorkflowConstants.DeptPkh, StringComparison.OrdinalIgnoreCase);

        async Task<string> ResolveItemSourceCodeAsync(DebtDocument doc, DebtItem item)
        {
            var itemSrcCode = item.SourceDepartment?.Code?.Trim().ToUpperInvariant()
                              ?? await GetDeptCodeAsync(item.SourceDepartmentId);

            if (!string.IsNullOrWhiteSpace(itemSrcCode)
                && !string.Equals(itemSrcCode, WorkflowConstants.DeptPkh, StringComparison.OrdinalIgnoreCase))
            {
                return itemSrcCode;
            }

            var itemCreatorDept = await GetUserDeptCodeAsync(item.CreatedByUserId);
            if (IsSpecificSalesCode(itemCreatorDept))
                return itemCreatorDept!;

            var docCreatorDept = doc.CreatedByUser?.Department?.Code?.Trim().ToUpperInvariant()
                                 ?? await GetUserDeptCodeAsync(doc.CreatedByUserId);
            if (IsSpecificSalesCode(docCreatorDept))
                return docCreatorDept!;

            var currentDept = doc.CurrentDepartment?.Code?.Trim().ToUpperInvariant()
                              ?? await GetDeptCodeAsync(doc.CurrentDepartmentId);
            if (IsSpecificSalesCode(currentDept))
                return currentDept!;

            if (doc.History != null)
            {
                foreach (var h in doc.History.OrderBy(x => x.CreatedAt))
                {
                    var toCode = h.ToDepartment?.Code?.Trim().ToUpperInvariant() ?? await GetDeptCodeAsync(h.ToDepartmentId);
                    if (IsSpecificSalesCode(toCode))
                        return toCode!;

                    var fromCode = h.FromDepartment?.Code?.Trim().ToUpperInvariant() ?? await GetDeptCodeAsync(h.FromDepartmentId);
                    if (IsSpecificSalesCode(fromCode))
                        return fromCode!;
                }
            }

            foreach (var sibling in doc.DebtItems)
            {
                var sibCode = sibling.SourceDepartment?.Code?.Trim().ToUpperInvariant()
                              ?? await GetDeptCodeAsync(sibling.SourceDepartmentId);
                if (IsSpecificSalesCode(sibCode))
                    return sibCode!;
            }

            return !string.IsNullOrWhiteSpace(itemSrcCode)
                ? itemSrcCode
                : GetOriginDepartmentCode(doc);
        }

        var workDays = calendar.GetWorkingDaysInMonth(year, month, holidayMap);
        var workingDaysInMonth = workDays.Count;

        var periodStart = new DateOnly(year, month, 1);
        var prevPeriodEnd = periodStart.AddDays(-1);
        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var rawPeriodEnd = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var periodEnd = (year == todayVn.Year && month == todayVn.Month && todayVn < rawPeriodEnd)
            ? todayVn
            : rawPeriodEnd;

        var docs = await kpiRepo.GetDocumentsForKpiAsync(cfg.EffectiveFrom);
        var periodId = existingPeriod?.Id ?? Guid.NewGuid();
        var newViolations = new List<KpiViolationItem>();

        foreach (var doc in docs)
        {
            var wf = NormalizeWorkflowType(doc.WorkflowType);
            var startUtc = ResolveWorkflowStartUtc(doc, wf);
            if (!startUtc.HasValue) continue;

            var t0Date = ToVnDate(startUtc.Value);
            if (t0Date > periodEnd) continue;

            foreach (var item in doc.DebtItems)
            {
                var resolvedSourceCode = await ResolveItemSourceCodeAsync(doc, item);
                var violation = EvaluateDebtItem(
                    periodId, doc, item, cfg, t0Date,
                    periodStart, periodEnd, prevPeriodEnd, holidayMap, preservedOverrides,
                    resolvedSourceCode, pqlnDeptId, pdvDeptId);
                if (violation != null)
                    newViolations.Add(violation);
            }

            if (wf == WorkflowConstants.WorkflowStandard)
            {
                var pktViolation = EvaluatePdvToPktTransfer(
                    periodId, doc, cfg,
                    periodStart, periodEnd, prevPeriodEnd, holidayMap, preservedOverrides);
                if (pktViolation != null)
                    newViolations.Add(pktViolation);
            }
        }

        if (existingPeriod == null)
        {
            var newPeriod = new KpiPeriod
            {
                Id = periodId,
                Year = year,
                Month = month,
                WorkingDaysInMonth = workingDaysInMonth,
                Status = "Draft",
                CalculatedAt = DateTime.UtcNow,
                Violations = newViolations
            };
            await kpiRepo.SaveNewPeriodAsync(newPeriod);
            return await BuildPeriodDtoAsync(newPeriod, cfg);
        }
        else
        {
            existingPeriod.WorkingDaysInMonth = workingDaysInMonth;
            existingPeriod.CalculatedAt = DateTime.UtcNow;
            await kpiRepo.ReplacePeriodViolationsAsync(existingPeriod, newViolations);

            var reloaded = await kpiRepo.GetPeriodAsync(year, month) ?? existingPeriod;
            return await BuildPeriodDtoAsync(reloaded, cfg);
        }
    }
    private static DateTime? ResolveWorkflowStartUtc(DebtDocument doc, string wf)
    {
        if (wf == WorkflowConstants.WorkflowPkhPqln)
            return doc.PqlnApprovedAt ?? doc.SupPqlnApprovedAt;

        return doc.EntryPostedAt ?? doc.SupPdvApprovedEntryAt;
    }

    private static int ResolveItemSlaDays(KpiConfig cfg, string wf, string sourceCode, string targetCode)
    {
        if (wf == WorkflowConstants.WorkflowPkhPqln)
            return cfg.SlaPkhToPqlnDays;

        if (wf == WorkflowConstants.WorkflowDirectPdv)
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

    private KpiViolationItem? EvaluateDebtItem(
        Guid periodId,
        DebtDocument doc,
        DebtItem item,
        KpiConfig cfg,
        DateOnly t0Date,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly prevPeriodEnd,
        IReadOnlyDictionary<DateOnly, bool> holidayMap,
        Dictionary<(Guid, Guid?), (string? OverrideDept, bool IsExcluded, string? AdminNote)> preservedOverrides,
        string sourceCode,
        Guid? pqlnDeptId,
        Guid? pdvDeptId)
    {
        var wf = NormalizeWorkflowType(doc.WorkflowType);
        var targetCode = GetTargetDepartmentCode(item, doc.WorkflowType, pqlnDeptId, pdvDeptId);

        var slaDays = ResolveItemSlaDays(cfg, wf, sourceCode, targetCode);
        var slaDueDate = calendar.AddWorkingDays(t0Date, slaDays, holidayMap);
        var actualCompletedDate = ResolveDebtItemCompletedDate(item, targetCode);

        var fallbackOrigin = GetOriginDepartmentCode(doc);

        // Nộp đúng hạn hoặc trước hạn -> không vi phạm
        if (actualCompletedDate.HasValue && actualCompletedDate.Value <= slaDueDate)
            return null;

        var isCarriedOver = slaDueDate < periodStart;
        if (isCarriedOver && actualCompletedDate.HasValue && actualCompletedDate.Value < periodStart)
            return null;

        var evalEnd = actualCompletedDate.HasValue && actualCompletedDate.Value <= periodEnd
            ? actualCompletedDate.Value
            : periodEnd;

        // Chưa đến hạn SLA trong kỳ đánh giá hiện tại (VD: hạn sang tháng sau) -> chưa vi phạm
        if (evalEnd <= slaDueDate)
            return null;

        var delayStartExclusive = isCarriedOver ? prevPeriodEnd : slaDueDate;
        var delayDays = calendar.CountWorkingDaysBetween(delayStartExclusive, evalEnd, holidayMap);
        if (delayDays <= 0)
            return null;

        var (pkhDays, pqlnDays, pdvDays) = ComputeStageReferenceDays(doc, item, sourceCode, t0Date, evalEnd, holidayMap);

        var key = (doc.Id, (Guid?)item.Id);
        preservedOverrides.TryGetValue(key, out var prev);

        var autoDept = sourceCode;
        var finalDept = string.IsNullOrWhiteSpace(prev.OverrideDept) ? autoDept : prev.OverrideDept!;

        return new KpiViolationItem
        {
            KpiPeriodId = periodId,
            DebtDocumentId = doc.Id,
            DebtItemId = item.Id,
            DocumentNumber = doc.DocumentNumber,
            CustomerName = doc.CustomerName,
            ItemName = $"{item.ItemName} (Nợ {targetCode})",
            WorkflowType = doc.WorkflowType,
            IssueDate = t0Date,
            SlaDueDate = slaDueDate,
            ActualCompletedDate = actualCompletedDate,
            PkhDays = pkhDays,
            PqlnDays = pqlnDays,
            PdvDays = pdvDays,
            DelayWorkingDays = delayDays,
            IsCarriedOver = isCarriedOver,
            AutoSuggestedDepartmentCode = autoDept,
            OverrideDepartmentCode = prev.OverrideDept,
            FinalDepartmentCode = finalDept,
            IsExcluded = prev.IsExcluded,
            AdminNote = prev.AdminNote
        };
    }

    private KpiViolationItem? EvaluatePdvToPktTransfer(
        Guid periodId,
        DebtDocument doc,
        KpiConfig cfg,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly prevPeriodEnd,
        IReadOnlyDictionary<DateOnly, bool> holidayMap,
        Dictionary<(Guid, Guid?), (string? OverrideDept, bool IsExcluded, string? AdminNote)> preservedOverrides)
    {
        if (NormalizeWorkflowType(doc.WorkflowType) != WorkflowConstants.WorkflowStandard)
            return null;

        var readyUtc = doc.History?
            .Where(h => h.StatusAfter == DocumentStatus.PdvPendingTransferPkt)
            .OrderBy(h => h.CreatedAt)
            .Select(h => (DateTime?)h.CreatedAt)
            .FirstOrDefault();

        if (!readyUtc.HasValue && doc.Status is DocumentStatus.PdvPendingTransferPkt
            or DocumentStatus.PktPendingReceive
            or DocumentStatus.PktReceived
            or DocumentStatus.PktRejected
            or DocumentStatus.Completed)
        {
            readyUtc = doc.CompletedAt ?? doc.PktTransferredAt;
        }

        if (!readyUtc.HasValue)
            return null;

        var t0Date = ToVnDate(readyUtc.Value);
        if (t0Date > periodEnd)
            return null;

        var slaDueDate = calendar.AddWorkingDays(t0Date, cfg.SlaPdvToPktDays, holidayMap);

        // Nếu PKT đã từ chối nhận lại bộ hồ sơ (PktRejected), xem như chưa bàn giao xong cho đến khi PDV chuyển lại
        var isHandoverDone = doc.Status is DocumentStatus.PktPendingReceive
            or DocumentStatus.PktReceived
            or DocumentStatus.Completed;
        var actualCompletedDate = isHandoverDone && doc.PktTransferredAt.HasValue
            ? ToVnDate(doc.PktTransferredAt.Value)
            : (DateOnly?)null;

        if (actualCompletedDate.HasValue && actualCompletedDate.Value <= slaDueDate)
            return null;

        var isCarriedOver = slaDueDate < periodStart;
        if (isCarriedOver && actualCompletedDate.HasValue && actualCompletedDate.Value < periodStart)
            return null;

        var evalEnd = actualCompletedDate.HasValue && actualCompletedDate.Value <= periodEnd
            ? actualCompletedDate.Value
            : periodEnd;

        if (evalEnd <= slaDueDate)
            return null;

        var delayStartExclusive = isCarriedOver ? prevPeriodEnd : slaDueDate;
        var delayDays = calendar.CountWorkingDaysBetween(delayStartExclusive, evalEnd, holidayMap);
        if (delayDays <= 0)
            return null;

        var key = (doc.Id, (Guid?)null);
        preservedOverrides.TryGetValue(key, out var prev);

        var autoDept = WorkflowConstants.DeptPdv;
        var finalDept = string.IsNullOrWhiteSpace(prev.OverrideDept) ? autoDept : prev.OverrideDept!;

        return new KpiViolationItem
        {
            KpiPeriodId = periodId,
            DebtDocumentId = doc.Id,
            DebtItemId = null,
            DocumentNumber = doc.DocumentNumber,
            CustomerName = doc.CustomerName,
            ItemName = "Chậm bàn giao hồ sơ sang PKT",
            WorkflowType = doc.WorkflowType,
            IssueDate = t0Date,
            SlaDueDate = slaDueDate,
            ActualCompletedDate = actualCompletedDate,
            PkhDays = 0,
            PqlnDays = 0,
            PdvDays = delayDays,
            DelayWorkingDays = delayDays,
            IsCarriedOver = isCarriedOver,
            AutoSuggestedDepartmentCode = autoDept,
            OverrideDepartmentCode = prev.OverrideDept,
            FinalDepartmentCode = finalDept,
            IsExcluded = prev.IsExcluded,
            AdminNote = prev.AdminNote
        };
    }

    private static DateOnly? ResolveDebtItemCompletedDate(DebtItem item, string targetCode)
    {
        if (!item.IsSupplemented || !item.SupplementedAt.HasValue)
            return null;

        var isVerified = string.Equals(targetCode, WorkflowConstants.DeptPdv, StringComparison.OrdinalIgnoreCase)
            ? item.IsVerifiedByPdv
            : item.IsVerifiedByPqln;

        // Lấy ngày bổ sung cuối cùng đã được phòng tiếp theo xác nhận làm mốc hoàn thành
        return isVerified ? ToVnDate(item.SupplementedAt.Value) : null;
    }

    private (int PkhDays, int PqlnDays, int PdvDays) ComputeStageReferenceDays(
        DebtDocument doc,
        DebtItem item,
        string sourceCode,
        DateOnly t0Date,
        DateOnly evalEnd,
        IReadOnlyDictionary<DateOnly, bool> holidayMap)
    {
        var suppDate = item.SupplementedAt.HasValue ? ToVnDate(item.SupplementedAt.Value) : (DateOnly?)null;

        var borrowerEnd = suppDate.HasValue && suppDate.Value < evalEnd ? suppDate.Value : evalEnd;
        var borrowerDebtDays = borrowerEnd > t0Date
            ? calendar.CountWorkingDaysBetween(t0Date, borrowerEnd, holidayMap)
            : 0;

        var verifierWaitDays = 0;
        if (suppDate.HasValue && evalEnd > suppDate.Value)
        {
            var verifyStart = suppDate.Value > t0Date ? suppDate.Value : t0Date;
            verifierWaitDays = calendar.CountWorkingDaysBetween(verifyStart, evalEnd, holidayMap);
        }

        var targetCode = GetTargetDepartmentCode(item, doc.WorkflowType);
        var pkhDays = WorkflowConstants.IsSalesDept(sourceCode) ? borrowerDebtDays : 0;
        var pqlnDays = sourceCode == "PQLN" ? borrowerDebtDays : (targetCode == "PQLN" ? verifierWaitDays : 0);
        var pdvDays = targetCode == "PDV" ? verifierWaitDays : 0;

        return (pkhDays, pqlnDays, pdvDays);
    }

    public async Task<KpiPeriodDetailDto> UpdateViolationOverrideAsync(Guid violationId, UpdateViolationOverrideRequest request, Guid adminUserId)
    {
        await EnsureAdminAsync(adminUserId);
        var item = await kpiRepo.GetViolationItemAsync(violationId)
            ?? throw new InvalidOperationException("Không tìm thấy dòng vi phạm");

        if (item.KpiPeriod?.Status == "Finalized")
            throw new InvalidOperationException("Kỳ KPI đã chốt, không thể chỉnh sửa đối soát");

        item.OverrideDepartmentCode = string.IsNullOrWhiteSpace(request.OverrideDepartmentCode)
            ? null
            : request.OverrideDepartmentCode.Trim().ToUpperInvariant();
        item.FinalDepartmentCode = item.OverrideDepartmentCode ?? item.AutoSuggestedDepartmentCode;
        item.IsExcluded = request.IsExcluded;
        item.AdminNote = string.IsNullOrWhiteSpace(request.AdminNote) ? null : request.AdminNote.Trim();

        await kpiRepo.UpdateViolationItemAsync(item);

        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        var period = await kpiRepo.GetPeriodAsync(item.KpiPeriod!.Year, item.KpiPeriod.Month)
            ?? throw new InvalidOperationException("Không tìm thấy kỳ KPI");
        return await BuildPeriodDtoAsync(period, cfg);
    }

    public async Task<KpiPeriodDetailDto> FinalizePeriodAsync(int year, int month, string? notes, Guid adminUserId)
    {
        await EnsureAdminAsync(adminUserId);
        var period = await kpiRepo.GetPeriodAsync(year, month)
            ?? throw new InvalidOperationException("Vui lòng tính toán dữ liệu kỳ trước khi chốt");

        period.Status = "Finalized";
        period.FinalizedAt = DateTime.UtcNow;
        period.FinalizedByUserId = adminUserId;
        if (!string.IsNullOrWhiteSpace(notes))
            period.Notes = notes.Trim();

        await kpiRepo.UpdatePeriodAsync(period);
        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        return await BuildPeriodDtoAsync(period, cfg);
    }

    public async Task<KpiPeriodDetailDto> ReopenPeriodAsync(int year, int month, Guid adminUserId)
    {
        await EnsureAdminAsync(adminUserId);
        var period = await kpiRepo.GetPeriodAsync(year, month)
            ?? throw new InvalidOperationException("Không tìm thấy kỳ KPI");

        period.Status = "Draft";
        period.FinalizedAt = null;
        period.FinalizedByUserId = null;

        await kpiRepo.UpdatePeriodAsync(period);
        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        return await BuildPeriodDtoAsync(period, cfg);
    }

    public async Task<KpiCumulativeReportDto> GetCumulativeReportAsync(int fromYear, int fromMonth, int toYear, int toMonth)
    {
        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        var periods = await kpiRepo.GetPeriodsInRangeAsync(fromYear, fromMonth, toYear, toMonth);

        var monthlyBreakdown = periods
            .Select(p => new KpiMonthSummaryDto(p.Year, p.Month, p.Status, p.WorkingDaysInMonth, ComputeDepartmentScores(p, cfg)))
            .ToList();

        var allViolations = periods.SelectMany(p => p.Violations);
        var cumulative = GetEffectiveDepartments(allViolations).Select(dept =>
        {
            var deptMonths = monthlyBreakdown
                .SelectMany(m => m.DepartmentScores)
                .Where(s => s.DepartmentCode == dept.Code)
                .ToList();

            var countPenalty = deptMonths.Sum(x => x.CountPenalty);
            var delayPenalty = deptMonths.Sum(x => x.DelayPenalty);

            return new DepartmentKpiScoreDto(
                dept.Code,
                dept.Name,
                deptMonths.Sum(x => x.DistinctLateDays),
                deptMonths.Sum(x => x.WorkingDaysInMonth),
                countPenalty,
                deptMonths.Sum(x => x.ViolationItemCount),
                deptMonths.Sum(x => x.TotalDelayWorkingDays),
                delayPenalty,
                countPenalty + delayPenalty);
        }).ToList();

        return new KpiCumulativeReportDto(fromYear, fromMonth, toYear, toMonth, cumulative, monthlyBreakdown);
    }

    public async Task<byte[]> ExportCumulativeExcelAsync(int fromYear, int fromMonth, int toYear, int toMonth)
    {
        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        var report = await GetCumulativeReportAsync(fromYear, fromMonth, toYear, toMonth);
        var periods = await kpiRepo.GetPeriodsInRangeAsync(fromYear, fromMonth, toYear, toMonth);

        var summaryRows = new List<string[]>
        {
            new[] { $"BÁO CÁO ĐIỂM TRỪ KPI CHỨNG TỪ NỢ ({fromMonth:D2}/{fromYear} - {toMonth:D2}/{toYear})" },
            new[] { "Mã phòng", "Tên phòng", "Số ngày phát sinh nợ (II.1)", "Tổng ngày làm việc", "Điểm trừ SL chứng từ (II.1)", "Số chứng từ nợ (II.2)", "Tổng ngày nợ", "Điểm trừ thời gian nợ (II.2)", "Tổng điểm trừ" }
        };

        foreach (var d in report.CumulativeScores)
        {
            summaryRows.Add(
            [
                d.DepartmentCode,
                d.DepartmentName,
                d.DistinctLateDays.ToString(),
                d.WorkingDaysInMonth.ToString(),
                d.CountPenalty.ToString("0.####"),
                d.ViolationItemCount.ToString(),
                d.TotalDelayWorkingDays.ToString(),
                d.DelayPenalty.ToString("0.####"),
                d.TotalPenalty.ToString("0.####")
            ]);
        }

        var detailRows = new List<string[]>
        {
            new[] { "Kỳ", "Số văn bản", "Khách hàng", "Chứng từ nợ", "Luồng", "Ngày bắt đầu SLA", "Hạn SLA", "Ngày hoàn tất", "Ngày nợ của phòng nợ", "Ngày chờ xác nhận", "Số ngày trễ tính KPI", "Điểm trừ II.2", "Phòng chịu lỗi", "Chuyển tiếp kỳ trước", "Loại trừ", "Ghi chú" }
        };

        foreach (var p in periods)
        {
            foreach (var v in p.Violations.OrderBy(x => x.SlaDueDate))
            {
                var penalty = v.IsExcluded ? 0m : CalculateSingleItemDelayPenalty(v.DelayWorkingDays, cfg);
                var borrowerDays = v.AutoSuggestedDepartmentCode == "PQLN" ? v.PqlnDays : v.PkhDays;
                var verifyWaitDays = v.PdvDays > 0 ? v.PdvDays : (WorkflowConstants.IsSalesDept(v.AutoSuggestedDepartmentCode) ? v.PqlnDays : 0);

                detailRows.Add(
                [
                    $"{p.Month:D2}/{p.Year}",
                    v.DocumentNumber,
                    v.CustomerName,
                    v.ItemName,
                    v.WorkflowType,
                    v.IssueDate.ToString("dd/MM/yyyy"),
                    v.SlaDueDate.ToString("dd/MM/yyyy"),
                    v.ActualCompletedDate?.ToString("dd/MM/yyyy") ?? "Chưa hoàn tất",
                    borrowerDays.ToString(),
                    verifyWaitDays.ToString(),
                    v.DelayWorkingDays.ToString(),
                    penalty.ToString("0.####"),
                    v.FinalDepartmentCode,
                    v.IsCarriedOver ? "Có" : "Không",
                    v.IsExcluded ? "Có" : "Không",
                    v.AdminNote ?? ""
                ]);
            }
        }

        return SimpleXlsxExporter.BuildWorkbook(
        [
            ("TongHopKPI", summaryRows),
            ("ChiTietChungTuNo", detailRows)
        ]);
    }

    private async Task<KpiPeriodDetailDto> BuildPeriodDtoAsync(KpiPeriod p, KpiConfig cfg)
    {
        var scores = ComputeDepartmentScores(p, cfg);
        var officerByViolationId = await ResolveOfficerNamesByViolationAsync(p.Violations);

        var items = p.Violations
            .OrderBy(x => x.IsExcluded)
            .ThenBy(x => x.SlaDueDate)
            .ThenBy(x => x.DocumentNumber)
            .Select(v => new KpiViolationItemDto(
                v.Id, v.DebtDocumentId, v.DebtItemId, v.DocumentNumber, v.CustomerName, v.ItemName,
                v.WorkflowType, v.IssueDate, v.SlaDueDate, v.ActualCompletedDate,
                v.PkhDays, v.PqlnDays, v.PdvDays, v.DelayWorkingDays,
                v.IsExcluded ? 0m : CalculateSingleItemDelayPenalty(v.DelayWorkingDays, cfg),
                v.IsCarriedOver, v.AutoSuggestedDepartmentCode, v.OverrideDepartmentCode,
                v.FinalDepartmentCode, v.IsExcluded, v.AdminNote,
                officerByViolationId.GetValueOrDefault(v.Id)))
            .ToList();

        return new KpiPeriodDetailDto(
            p.Id, p.Year, p.Month, p.WorkingDaysInMonth,
            p.Status, p.CalculatedAt, p.FinalizedAt, p.Notes, scores, items);
    }

    private async Task<Dictionary<Guid, string>> ResolveOfficerNamesByViolationAsync(IEnumerable<KpiViolationItem> violations)
    {
        var violationList = violations.ToList();
        var result = new Dictionary<Guid, string>();
        if (violationList.Count == 0) return result;

        var docIds = violationList.Select(v => v.DebtDocumentId).ToHashSet();
        var docs = (await kpiRepo.GetDocumentsForKpiAsync(DateOnly.MinValue))
            .Where(d => docIds.Contains(d.Id))
            .ToDictionary(d => d.Id);

        var userCache = new Dictionary<Guid, (string Display, string? DeptCode)>();
        var deptCache = new Dictionary<Guid, string?>();

        async Task<(string Display, string? DeptCode)?> GetUserInfoAsync(Guid? userId)
        {
            if (!userId.HasValue || userId.Value == Guid.Empty) return null;
            var uid = userId.Value;

            if (userCache.TryGetValue(uid, out var cached))
                return string.IsNullOrWhiteSpace(cached.Display) ? null : cached;

            var u = await users.GetByIdAsync(uid);
            if (u == null)
            {
                userCache[uid] = ("", null);
                return null;
            }

            string? deptCode = null;
            if (u.DepartmentId.HasValue)
            {
                if (!deptCache.TryGetValue(u.DepartmentId.Value, out deptCode))
                {
                    var d = await departments.GetByIdAsync(u.DepartmentId.Value);
                    deptCode = d?.Code;
                    deptCache[u.DepartmentId.Value] = deptCode;
                }
            }

            var account = !string.IsNullOrWhiteSpace(u.Email) ? u.Email.Split('@')[0] : "";
            var display = !string.IsNullOrWhiteSpace(u.Name)
                ? (string.IsNullOrWhiteSpace(account) ? u.Name : $"{u.Name} ({account})")
                : account;

            userCache[uid] = (display, deptCode);
            return string.IsNullOrWhiteSpace(display) ? null : (display, deptCode);
        }

        static Guid? ToNullableGuid(Guid? id) => id.HasValue && id.Value != Guid.Empty ? id : null;

        foreach (var v in violationList)
        {
            if (!docs.TryGetValue(v.DebtDocumentId, out var doc)) continue;

            var item = v.DebtItemId.HasValue
                ? doc.DebtItems.FirstOrDefault(x => x.Id == v.DebtItemId.Value)
                : null;

            var pkhCreator = await GetUserInfoAsync(ToNullableGuid(doc.CreatedByUserId));
            var targetDept = v.FinalDepartmentCode;

            if (string.Equals(targetDept, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase))
            {
                var itemSupp = item != null ? await GetUserInfoAsync(ToNullableGuid(item.SupplementedByUserId)) : null;
                var itemCreator = item != null ? await GetUserInfoAsync(ToNullableGuid(item.CreatedByUserId)) : null;
                var pqlnReceiver = await GetUserInfoAsync(ToNullableGuid(doc.PqlnReceiverId));
                var pqlnApprover = await GetUserInfoAsync(ToNullableGuid(doc.SupPqlnApproverId));

                var pqlnOfficer =
                    (itemSupp?.DeptCode == WorkflowConstants.DeptPqln ? itemSupp?.Display : null)
                    ?? (itemCreator?.DeptCode == WorkflowConstants.DeptPqln ? itemCreator?.Display : null)
                    ?? pqlnReceiver?.Display
                    ?? pqlnApprover?.Display;

                var text = !string.IsNullOrWhiteSpace(pqlnOfficer)
                    ? pqlnOfficer
                    : "Chưa phân công cán bộ PQLN";

                if (!string.IsNullOrWhiteSpace(pkhCreator?.Display))
                    text += $" · Hồ sơ PKH: {pkhCreator.Value.Display}";

                result[v.Id] = text;
            }
            else if (string.Equals(targetDept, WorkflowConstants.DeptPdv, StringComparison.OrdinalIgnoreCase))
            {
                var pdvReceiver = await GetUserInfoAsync(ToNullableGuid(doc.PdvReceiverId));
                var itemSupp = item != null ? await GetUserInfoAsync(ToNullableGuid(item.SupplementedByUserId)) : null;
                var pdvApprover = await GetUserInfoAsync(ToNullableGuid(doc.SupPdvEntryApproverId));

                var pdvOfficer =
                    pdvReceiver?.Display
                    ?? (itemSupp?.DeptCode == WorkflowConstants.DeptPdv ? itemSupp?.Display : null)
                    ?? pdvApprover?.Display;

                var text = !string.IsNullOrWhiteSpace(pdvOfficer)
                    ? pdvOfficer
                    : "Chưa phân công cán bộ PDV";

                if (!string.IsNullOrWhiteSpace(pkhCreator?.Display))
                    text += $" · Hồ sơ PKH: {pkhCreator.Value.Display}";

                result[v.Id] = text;
            }
            else
            {
                var itemCreator = item != null ? await GetUserInfoAsync(ToNullableGuid(item.CreatedByUserId)) : null;
                var salesOfficer =
                    (itemCreator != null && WorkflowConstants.IsSalesDept(itemCreator.Value.DeptCode) ? itemCreator.Value.Display : null)
                    ?? pkhCreator?.Display;

                if (!string.IsNullOrWhiteSpace(salesOfficer))
                    result[v.Id] = salesOfficer;
            }
        }

        return result;
    }

    private static List<DepartmentKpiScoreDto> ComputeDepartmentScores(KpiPeriod p, KpiConfig cfg)
    {
        var active = p.Violations.Where(v => !v.IsExcluded).ToList();

        return GetEffectiveDepartments(p.Violations).Select(dept =>
        {
            var deptItems = active.Where(v => v.FinalDepartmentCode == dept.Code).ToList();

            var lateDates = deptItems
                .Where(v => !v.IsCarriedOver)
                .Select(v => v.SlaDueDate)
                .Distinct()
                .OrderBy(d => d)
                .ToList();

            var distinctLateDays = lateDates.Count;

            var countPenalty = p.WorkingDaysInMonth <= 0
                ? 0m
                : Math.Round(cfg.MonthlyMaxCountPenalty * distinctLateDays / p.WorkingDaysInMonth, 4, MidpointRounding.AwayFromZero);

            var totalDelayDays = deptItems.Sum(x => x.DelayWorkingDays);
            var delayPenalty = Math.Round(
                deptItems.Sum(v => CalculateSingleItemDelayPenalty(v.DelayWorkingDays, cfg)),
                4,
                MidpointRounding.AwayFromZero);

            return new DepartmentKpiScoreDto(
                dept.Code,
                dept.Name,
                distinctLateDays,
                p.WorkingDaysInMonth,
                countPenalty,
                deptItems.Count,
                totalDelayDays,
                delayPenalty,
                countPenalty + delayPenalty,
                lateDates);
        }).ToList();
    }

    private static decimal CalculateSingleItemDelayPenalty(int delayWorkingDays, KpiConfig cfg)
    {
        if (delayWorkingDays <= 0 || cfg.DelayCycleDays <= 0) return 0m;

        var ratio = (decimal)delayWorkingDays / cfg.DelayCycleDays;
        return cfg.DelayRoundingMode switch
        {
            "Floor" => Math.Floor(ratio) * cfg.DelayPenaltyRate,
            "Ceiling" => Math.Ceiling(ratio) * cfg.DelayPenaltyRate,
            _ => ratio * cfg.DelayPenaltyRate
        };
    }

    private static KpiConfigDto MapConfig(KpiConfig c) => new(
        c.Id, c.EffectiveFrom, c.MonthlyMaxCountPenalty, c.DelayPenaltyRate, c.DelayCycleDays,
        c.DelayRoundingMode, c.CompletionMilestoneType, c.SlaPkhDays, c.SlaPqlnDays, c.SlaPdvDays,
        c.DirectPdvTotalSlaDays, c.SlaPkhToPqlnDays, c.SlaPkhToPdvDays, c.SlaPqlnToPdvDays,
        c.SlaPdvToPktDays, c.UpdatedAt);
}