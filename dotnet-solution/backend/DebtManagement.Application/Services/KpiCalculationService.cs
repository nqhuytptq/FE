using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using static DebtManagement.Application.Services.DebtDocumentRules;
using static DebtManagement.Application.Services.DebtItemSlaCalculator;

namespace DebtManagement.Application.Services;

public class KpiCalculationService(
    IKpiRepository kpiRepo,
    IWorkingCalendarService calendar,
    IUserRepository users,
    IDepartmentRepository departments,
    ISystemSettingService settings) : IKpiCalculationService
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

    private static decimal NegatePenalty(decimal value) => value == 0m ? 0m : -value;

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
        var summaryRows = new List<XlsxCell[]>
        {
            new[] { XlsxCell.Text($"BẢNG KÊ CHI TIẾT TÍNH ĐIỂM TRỪ KPI - {departmentName.ToUpperInvariant()} ({departmentCode})", XlsxCellStyle.Section) },
            new[] { XlsxCell.Text($"Kỳ đánh giá: {periodLabel}", XlsxCellStyle.MetaValue) },
            Array.Empty<XlsxCell>(),
            new[] { XlsxCell.Text("1. SỐ ĐIỂM TRỪ THEO SỐ LƯỢNG CHỨNG TỪ NỢ", XlsxCellStyle.Section) },
            new[]
            {
                XlsxCell.Text("Kỳ tháng", XlsxCellStyle.Header),
                XlsxCell.Text("Số ngày làm việc", XlsxCellStyle.Header),
                XlsxCell.Text("Số ngày phát sinh nợ", XlsxCellStyle.Header),
                XlsxCell.Text("Các ngày phát sinh nợ cụ thể", XlsxCellStyle.Header),
                XlsxCell.Text("Công thức áp dụng", XlsxCellStyle.Header),
                XlsxCell.Text("Điểm trừ", XlsxCellStyle.Header)
            }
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
                XlsxCell.Text($"Tháng {m.Month:D2}/{m.Year} ({statusLabel})"),
                XlsxCell.Int(m.Score.WorkingDaysInMonth),
                XlsxCell.Int(m.Score.DistinctLateDays),
                XlsxCell.Text(lateDatesText),
                XlsxCell.Text(formulaText),
                XlsxCell.Decimal(NegatePenalty(m.Score.CountPenalty))
            ]);
        }

        if (isMultiMonth)
        {
            summaryRows.Add(
            [
                XlsxCell.Text("Tổng cộng", XlsxCellStyle.Section),
                XlsxCell.Int(monthlyScores.Sum(x => x.Score.WorkingDaysInMonth)),
                XlsxCell.Int(monthlyScores.Sum(x => x.Score.DistinctLateDays)),
                XlsxCell.Text($"Cộng dồn {monthlyScores.Count} kỳ", XlsxCellStyle.Section),
                XlsxCell.Text("-", XlsxCellStyle.Section),
                XlsxCell.Decimal(NegatePenalty(totalCountPenalty))
            ]);
        }

        summaryRows.Add(Array.Empty<XlsxCell>());
        summaryRows.Add([XlsxCell.Text($"2. KẾT LUẬN TỔNG HỢP ĐIỂM TRỪ ({summaryTimePhrase.ToUpperInvariant()})", XlsxCellStyle.Section)]);
        summaryRows.Add([XlsxCell.Text("Chỉ tiêu đánh giá", XlsxCellStyle.Header), XlsxCell.Text("Điểm trừ", XlsxCellStyle.Header)]);
        summaryRows.Add([XlsxCell.Text("Số điểm trừ theo số lượng chứng từ nợ (Mục II.1)"), XlsxCell.Decimal(NegatePenalty(totalCountPenalty))]);
        summaryRows.Add([XlsxCell.Text("Số điểm trừ theo thời gian nợ chứng từ (Mục II.2)"), XlsxCell.Decimal(NegatePenalty(totalDelayPenalty))]);
        summaryRows.Add([XlsxCell.Text("TỔNG ĐIỂM TRỪ KPI PHÒNG", XlsxCellStyle.Section), XlsxCell.Decimal(NegatePenalty(grandTotalPenalty))]);

        // =========================================================
        // SHEET 2: DANH SÁCH CHI TIẾT CHỨNG TỪ NỢ
        // =========================================================
        var detailRows = new List<XlsxCell[]>
        {
            new[] { XlsxCell.Text($"CHI TIẾT CHỨNG TỪ NỢ TÍNH ĐIỂM TRỪ KPI - {departmentName.ToUpperInvariant()} ({periodLabel})", XlsxCellStyle.Section) },
            new[] { XlsxCell.Text($"Quy tắc tính điểm trừ thời gian nợ: {roundingDesc}", XlsxCellStyle.MetaValue) },
            Array.Empty<XlsxCell>(),
            new[]
            {
                XlsxCell.Text("STT", XlsxCellStyle.Header),
                XlsxCell.Text("Kỳ", XlsxCellStyle.Header),
                XlsxCell.Text("Số văn bản", XlsxCellStyle.Header),
                XlsxCell.Text("Khách hàng", XlsxCellStyle.Header),
                XlsxCell.Text("Chứng từ nợ", XlsxCellStyle.Header),
                XlsxCell.Text("Chiều nợ / Quy lỗi", XlsxCellStyle.Header),
                XlsxCell.Text("Luồng xử lý", XlsxCellStyle.Header),
                XlsxCell.Text("Cán bộ phụ trách", XlsxCellStyle.Header),
                XlsxCell.Text("Cán bộ lập HS (PKH)", XlsxCellStyle.Header),
                XlsxCell.Text("Ngày bắt đầu SLA", XlsxCellStyle.Header),
                XlsxCell.Text("Hạn SLA", XlsxCellStyle.Header),
                XlsxCell.Text("Ngày hoàn tất", XlsxCellStyle.Header),
                XlsxCell.Text("PKH giữ (ngày)", XlsxCellStyle.Header),
                XlsxCell.Text("PQLN giữ (ngày)", XlsxCellStyle.Header),
                XlsxCell.Text("PDV giữ (ngày)", XlsxCellStyle.Header),
                XlsxCell.Text("Số ngày trễ (ngày LV)", XlsxCellStyle.Header),
                XlsxCell.Text("Điểm trừ", XlsxCellStyle.Header),
                XlsxCell.Text("Chuyển kỳ trước", XlsxCellStyle.Header),
                XlsxCell.Text("Phòng gợi ý", XlsxCellStyle.Header),
                XlsxCell.Text("Phòng chịu lỗi", XlsxCellStyle.Header),
                XlsxCell.Text("Ghi chú đối soát", XlsxCellStyle.Header)
            }
        };

        if (activeViolations.Count == 0)
        {
            detailRows.Add([XlsxCell.Blank(), XlsxCell.Blank(), XlsxCell.Text("Không có chứng từ nào nộp muộn bị tính điểm trừ trong kỳ này.")]);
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
                    XlsxCell.Int(stt++),
                    XlsxCell.Month(item.Year, item.Month),
                    XlsxCell.Text(v.DocumentNumber),
                    XlsxCell.Text(v.CustomerName),
                    XlsxCell.Text(cleanItemName),
                    XlsxCell.Text(flowDirection),
                    XlsxCell.Text(FormatWorkflowLabel(v.WorkflowType)),
                    XlsxCell.Text(primaryOfficer ?? "Chưa xác định"),
                    XlsxCell.Text(pkhCreator ?? "-"),
                    XlsxCell.Date(v.IssueDate),
                    XlsxCell.Date(v.SlaDueDate),
                    XlsxCell.Date(v.ActualCompletedDate, v.DebtItemId == null ? (WorkflowConstants.IsLateStorageChoice(v.ItemName) ? "Chưa chọn" : "Chưa bàn giao") : "Chưa xong"),
                    XlsxCell.Int(v.PkhDays),
                    WorkflowConstants.IsDirectFlow(v.WorkflowType) ? XlsxCell.Text("-") : XlsxCell.Int(v.PqlnDays),
                    XlsxCell.Int(v.PdvDays),
                    XlsxCell.Int(v.DelayWorkingDays),
                    XlsxCell.Decimal(NegatePenalty(v.CalculatedDelayPenalty)),
                    XlsxCell.Text(v.IsCarriedOver ? "Có" : "Không"),
                    XlsxCell.Text(v.AutoSuggestedDepartmentCode),
                    XlsxCell.Text(v.FinalDepartmentCode),
                    XlsxCell.Text(v.AdminNote ?? "")
                ]);
            }

            // Dòng trống để Excel không tự kéo vùng lọc xuống dòng tổng cộng
            detailRows.Add(Array.Empty<XlsxCell>());
            detailRows.Add(
            [
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Text($"Tổng cộng ({activeViolations.Count} chứng từ nộp muộn)", XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Int(activeViolations.Sum(x => x.Violation.DelayWorkingDays)),
                XlsxCell.Decimal(NegatePenalty(totalDelayPenalty)),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section),
                XlsxCell.Blank(XlsxCellStyle.Section)
            ]);
        }

        if (excludedViolations.Count > 0)
        {
            detailRows.Add(Array.Empty<XlsxCell>());
            detailRows.Add([XlsxCell.Text("DANH SÁCH CHỨNG TỪ ĐƯỢC LOẠI TRỪ (KHÔNG TÍNH KPI)", XlsxCellStyle.Section)]);
            detailRows.Add(
            [
                XlsxCell.Text("STT", XlsxCellStyle.Header),
                XlsxCell.Text("Kỳ", XlsxCellStyle.Header),
                XlsxCell.Text("Số văn bản", XlsxCellStyle.Header),
                XlsxCell.Text("Khách hàng", XlsxCellStyle.Header),
                XlsxCell.Text("Chứng từ nợ", XlsxCellStyle.Header),
                XlsxCell.Text("Hạn SLA", XlsxCellStyle.Header),
                XlsxCell.Text("Số ngày trễ", XlsxCellStyle.Header),
                XlsxCell.Text("Cán bộ liên quan", XlsxCellStyle.Header),
                XlsxCell.Text("Lý do loại trừ", XlsxCellStyle.Header)
            ]);

            int exStt = 1;
            foreach (var item in excludedViolations)
            {
                var v = item.Violation;
                detailRows.Add(
                [
                    XlsxCell.Int(exStt++),
                    XlsxCell.Month(item.Year, item.Month),
                    XlsxCell.Text(v.DocumentNumber),
                    XlsxCell.Text(v.CustomerName),
                    XlsxCell.Text(v.ItemName),
                    XlsxCell.Date(v.SlaDueDate),
                    XlsxCell.Int(v.DelayWorkingDays),
                    XlsxCell.Text(v.OfficerName ?? "-"),
                    XlsxCell.Text(v.AdminNote ?? "")
                ]);
            }
        }

        return SimpleXlsxExporter.BuildStyledWorkbook(
        [
            new XlsxSheetSpec(
                "TongHop_DiemKPI",
                summaryRows,
                FreezeRows: 0,
                EnableAutoFilter: false,
                ColumnWidths: [42, 18, 22, 34, 24, 16]),
            new XlsxSheetSpec(
                "ChiTiet_ChungTuNo",
                detailRows,
                FreezeRows: 4,
                EnableAutoFilter: activeViolations.Count > 0,
                // Chỉ lọc phần chi tiết, không gồm dòng tổng cộng và bảng loại trừ bên dưới
                AutoFilterLastRow: 4 + activeViolations.Count,
                ColumnWidths: [6, 11, 18, 26, 28, 18, 20, 24, 24, 19, 13, 16, 14, 14, 14, 16, 12, 14, 13, 13, 28])
        ]);
    }

    private static (string CleanItemName, string? OwedToDept) ParseViolationItemLabel(KpiViolationItemDto v)
    {
        if (v.DebtItemId == null)
            return (v.ItemName, WorkflowConstants.IsLateStorageChoice(v.ItemName) ? null : "PKT");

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
        WorkflowConstants.WorkflowPgdInternal => "Nội bộ PGD tại quầy",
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
        var user = await users.GetFreshByIdAsync(userId)
            ?? throw new UnauthorizedAccessException("Tài khoản không tồn tại");
        if (!user.IsActive)
            throw new UnauthorizedAccessException("Tài khoản đã bị khóa. Vui lòng liên hệ Quản trị viên.");
        var dept = user.DepartmentId.HasValue
            ? await departments.GetByIdAsync(user.DepartmentId.Value)
            : null;

        if (!WorkflowConstants.IsGlobalViewer(user.Role, dept?.Code))
            throw new UnauthorizedAccessException("Chỉ Quản trị viên (Admin) hoặc Phòng Kế toán (PKT) mới được thực hiện thao tác này");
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
        if (r.MonthlyMaxCountPenalty < 0m || r.DelayPenaltyRate < 0m)
            throw new InvalidOperationException("Điểm trừ cấu hình không được âm");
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

    public async Task<KpiPeriodDetailDto?> GetPeriodAsync(int year, int month, Guid currentUserId)
    {
        await EnsureAdminAsync(currentUserId);
        var period = await kpiRepo.GetPeriodAsync(year, month);
        if (period == null) return null;
        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        return await BuildPeriodDtoAsync(period, cfg);
    }

    public async Task<KpiPeriodDetailDto> CalculateOrRefreshPeriodAsync(int year, int month, Guid adminUserId)
    {
        await EnsureAdminAsync(adminUserId);

        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        var pktEnabledSince = (await settings.GetPktTransferSettingAsync()).EnabledSince;
        var holidayMap = await LoadHolidayMapAsync();
        var existingPeriod = await kpiRepo.GetPeriodAsync(year, month);

        if (existingPeriod?.Status == "Finalized")
            throw new InvalidOperationException($"Kỳ {month:D2}/{year} đã chốt. Vui lòng mở lại kỳ trước khi tính toán lại.");

        var preservedOverrides = existingPeriod?.Violations
            .GroupBy(v => (v.DebtDocumentId, v.DebtItemId))
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var v = g.First();
                    return (v.OverrideDepartmentCode, v.IsExcluded, v.AdminNote);
                })
            ?? new();

        var pqlnDept = await departments.GetByCodeAsync(WorkflowConstants.DeptPqln);
        var pdvDept = await departments.GetByCodeAsync(WorkflowConstants.DeptPdv);
        var pqlnDeptId = pqlnDept?.Id;
        var pdvDeptId = pdvDept?.Id;

        // Nạp sẵn toàn bộ phòng ban và người dùng một lần (tránh truy vấn N+1 trong vòng lặp)
        var deptCodeCache = (await departments.GetAllAsync())
            .ToDictionary(x => x.Id, x => (string?)x.Code?.Trim().ToUpperInvariant());
        var allUsers = await users.GetAllAsync();
        var userDeptCodeCache = allUsers.ToDictionary(
            x => x.Id,
            x => x.Department?.Code?.Trim().ToUpperInvariant()
                 ?? (x.DepartmentId.HasValue && deptCodeCache.TryGetValue(x.DepartmentId.Value, out var c) ? c : null));

        async Task<string?> GetDeptCodeAsync(Guid? deptId)
        {
            if (!deptId.HasValue || deptId.Value == Guid.Empty) return null;
            if (deptCodeCache.TryGetValue(deptId.Value, out var cached)) return cached;
            var dept = await departments.GetByIdAsync(deptId.Value);
            var code = dept?.Code?.Trim().ToUpperInvariant();
            deptCodeCache[deptId.Value] = code;
            return code;
        }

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

            var sourceCodes = new Dictionary<Guid, string>();
            foreach (var item in doc.DebtItems)
                sourceCodes[item.Id] = await ResolveItemSourceCodeAsync(doc, item);

            // Luồng tiêu chuẩn tính nối tiếp: chặng sau chỉ bắt đầu khi chặng trước đã trả đủ chứng từ.
            var isStandard = wf == WorkflowConstants.WorkflowStandard;
            var pqlnStageStart = isStandard
                ? ResolveStageStart(t0Date, doc.DebtItems.Where(x => sourceCodes[x.Id] != WorkflowConstants.DeptPqln))
                : null;

            foreach (var item in doc.DebtItems)
            {
                var resolvedSourceCode = sourceCodes[item.Id];
                var stageStart = isStandard && resolvedSourceCode == WorkflowConstants.DeptPqln
                    ? pqlnStageStart
                    : t0Date;
                if (!stageStart.HasValue) continue; // PKH chưa trả đủ -> chưa tính SLA cho PQLN

                var violation = EvaluateDebtItem(
                    periodId, doc, item, cfg, stageStart.Value,
                    periodStart, periodEnd, prevPeriodEnd, holidayMap, preservedOverrides,
                    resolvedSourceCode, pqlnDeptId, pdvDeptId);
                if (violation != null)
                    newViolations.Add(violation);
            }

            // PDV phải gom đủ bộ mới chuyển PKT: một lượt cho cả hồ sơ, tính từ khi trả đủ toàn bộ chứng từ.
            // Chứng từ nợ PQLN phải được PQLN xác nhận mới coi là trả xong, để PDV không chịu thời gian PQLN chậm xác nhận.
            var awaitingPqln = isStandard && pqlnDeptId.HasValue
                && GetSalesItemsAwaitingPqln(doc.DebtItems, wf, pqlnDeptId.Value).Count > 0;
            var pktStageStart = isStandard && !awaitingPqln ? ResolveStageStart(t0Date, doc.DebtItems, includePqlnVerification: true) : null;
            // Luồng PKH -> PDV và nội bộ PGD: từ lần bổ sung cuối, bên tiếp nhận có cùng thời hạn để chuyển PKT hoặc chọn lưu tại PDV.
            if (WorkflowConstants.IsDirectFlow(wf))
                pktStageStart = ResolveStageStart(t0Date, doc.DebtItems);
            pktStageStart = ResolvePktStageStart(doc, pktStageStart, pktEnabledSince);
            if (pktStageStart.HasValue)
            {
                var pktViolation = EvaluatePdvToPktTransfer(
                    periodId, doc, cfg, pktStageStart.Value,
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
        var actualCompletedDate = ResolveDebtItemCompletedDate(item, wf, targetCode);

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

        var (pkhDays, pqlnDays, pdvDays) = ComputeStageReferenceDays(item, sourceCode, targetCode, t0Date, evalEnd, holidayMap);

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
            ItemName = $"{item.ItemName} (Nợ {(WorkflowConstants.IsPgdInternal(wf) ? WorkflowConstants.CounterUnitName : targetCode)})",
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

    /// <summary>
    /// Ngày bắt đầu tính hạn PDV → PKT theo cài đặt chuyển PKT; null nếu không tính: đang tắt, hồ sơ vào bước PKT trước lần bật
    /// gần nhất, hoặc đã hoàn tất mà không qua bước PKT. Không tính ngược về trước ngày bật.
    /// </summary>
    private static DateOnly? ResolvePktStageStart(DebtDocument doc, DateOnly? stageStart, DateTime? enabledSince)
    {
        if (!stageStart.HasValue || !enabledSince.HasValue) return null;

        var enteredAt = GetFinalStepEnteredUtc(doc) ?? doc.PktTransferredAt;
        if (enteredAt.HasValue ? enteredAt.Value < enabledSince.Value : doc.Status == DocumentStatus.Completed)
            return null;

        var enabledDate = ToVnDate(enabledSince.Value);
        return stageStart.Value < enabledDate ? enabledDate : stageStart;
    }

    private KpiViolationItem? EvaluatePdvToPktTransfer(
        Guid periodId,
        DebtDocument doc,
        KpiConfig cfg,
        DateOnly t0Date,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly prevPeriodEnd,
        IReadOnlyDictionary<DateOnly, bool> holidayMap,
        Dictionary<(Guid, Guid?), (string? OverrideDept, bool IsExcluded, string? AdminNote)> preservedOverrides)
    {
        if (!HasPdvFinalStep(doc.WorkflowType))
            return null;

        var isDirectPdv = WorkflowConstants.IsDirectFlow(doc.WorkflowType);
        var isPgdInternal = WorkflowConstants.IsPgdInternal(doc.WorkflowType);
        var slaDueDate = calendar.AddWorkingDays(t0Date, cfg.SlaPdvToPktDays, holidayMap);

        // Nếu PKT đã từ chối nhận lại bộ hồ sơ (PktRejected), xem như chưa bàn giao xong cho đến khi PDV chuyển lại
        var isHandoverDone = doc.Status is DocumentStatus.PktPendingReceive
            or DocumentStatus.PktReceived
            or DocumentStatus.Completed;
        var actualCompletedDate = isHandoverDone && doc.PktTransferredAt.HasValue
            ? ToVnDate(doc.PktTransferredAt.Value)
            : (DateOnly?)null;

        // Lưu tại PDV: tính trễ tới ngày chọn rồi dừng (kể cả khi chọn sau lần PKT từ chối).
        var storedAt = isDirectPdv ? GetStoredAtPdvUtc(doc) : null;
        if (storedAt.HasValue)
            actualCompletedDate = ToVnDate(storedAt.Value);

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

        // Nội bộ PGD: bộ phận Tác nghiệp thuộc PGD nên lỗi tính cho chính PGD đó, không tính cho PDV.
        var autoDept = isPgdInternal ? GetOriginDepartmentCode(doc) : WorkflowConstants.DeptPdv;
        var finalDept = string.IsNullOrWhiteSpace(prev.OverrideDept) ? autoDept : prev.OverrideDept!;

        return new KpiViolationItem
        {
            KpiPeriodId = periodId,
            DebtDocumentId = doc.Id,
            DebtItemId = null,
            DocumentNumber = doc.DocumentNumber,
            CustomerName = doc.CustomerName,
            ItemName = (isPgdInternal ? WorkflowConstants.KpiCounterPrefix : "") + (isDirectPdv && (storedAt.HasValue || !doc.PktTransferredAt.HasValue)
                ? WorkflowConstants.KpiLateStorageChoice
                : "Chậm bàn giao hồ sơ sang PKT"),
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

    private static DateOnly? ResolveDebtItemCompletedDate(DebtItem item, string wf, string targetCode)
    {
        if (!item.IsSupplemented || !item.SupplementedAt.HasValue)
            return null;

        // Luồng tiêu chuẩn: tính theo lần bổ sung cuối cùng, không chờ phòng nhận xác nhận
        // (khi bị từ chối, SupplementedAt đã bị xóa nên lần bổ sung lại sẽ là mốc mới).
        if (wf == WorkflowConstants.WorkflowStandard)
            return ToVnDate(item.SupplementedAt.Value);

        var isVerified = string.Equals(targetCode, WorkflowConstants.DeptPdv, StringComparison.OrdinalIgnoreCase)
            ? item.IsVerifiedByPdv
            : item.IsVerifiedByPqln;

        // Lấy ngày bổ sung cuối cùng đã được phòng tiếp theo xác nhận làm mốc hoàn thành
        return isVerified ? ToVnDate(item.SupplementedAt.Value) : null;
    }

    private (int PkhDays, int PqlnDays, int PdvDays) ComputeStageReferenceDays(
        DebtItem item,
        string sourceCode,
        string targetCode,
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

        var isSourcePqln = string.Equals(sourceCode, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase);
        var isTargetPqln = string.Equals(targetCode, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase);
        var isTargetPdv = string.Equals(targetCode, WorkflowConstants.DeptPdv, StringComparison.OrdinalIgnoreCase);

        var pkhDays = WorkflowConstants.IsSalesDept(sourceCode) ? borrowerDebtDays : 0;
        var pqlnDays = isSourcePqln ? borrowerDebtDays : (isTargetPqln ? verifierWaitDays : 0);
        var pdvDays = isTargetPdv ? verifierWaitDays : 0;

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

    public async Task<KpiCumulativeReportDto> GetCumulativeReportAsync(int fromYear, int fromMonth, int toYear, int toMonth, Guid currentUserId)
    {
        await EnsureAdminAsync(currentUserId);
        return await BuildCumulativeReportAsync(fromYear, fromMonth, toYear, toMonth);
    }

    private async Task<KpiCumulativeReportDto> BuildCumulativeReportAsync(int fromYear, int fromMonth, int toYear, int toMonth)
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

    public async Task<byte[]> ExportCumulativeExcelAsync(int fromYear, int fromMonth, int toYear, int toMonth, Guid currentUserId)
    {
        await EnsureAdminAsync(currentUserId);
        var cfg = await kpiRepo.GetOrCreateConfigAsync();
        var report = await BuildCumulativeReportAsync(fromYear, fromMonth, toYear, toMonth);
        var periods = await kpiRepo.GetPeriodsInRangeAsync(fromYear, fromMonth, toYear, toMonth);

        var summaryRows = new List<XlsxCell[]>
        {
            new[] { XlsxCell.Text($"BÁO CÁO ĐIỂM TRỪ KPI CHỨNG TỪ NỢ ({fromMonth:D2}/{fromYear} - {toMonth:D2}/{toYear})", XlsxCellStyle.Section) },
            new[]
            {
                XlsxCell.Text("Mã phòng", XlsxCellStyle.Header),
                XlsxCell.Text("Tên phòng", XlsxCellStyle.Header),
                XlsxCell.Text("Số ngày phát sinh nợ (II.1)", XlsxCellStyle.Header),
                XlsxCell.Text("Tổng ngày làm việc", XlsxCellStyle.Header),
                XlsxCell.Text("Điểm trừ SL chứng từ (II.1)", XlsxCellStyle.Header),
                XlsxCell.Text("Số chứng từ nợ (II.2)", XlsxCellStyle.Header),
                XlsxCell.Text("Tổng ngày nợ", XlsxCellStyle.Header),
                XlsxCell.Text("Điểm trừ thời gian nợ (II.2)", XlsxCellStyle.Header),
                XlsxCell.Text("Tổng điểm trừ", XlsxCellStyle.Header)
            }
        };

        foreach (var d in report.CumulativeScores)
        {
            summaryRows.Add(
            [
                XlsxCell.Text(d.DepartmentCode),
                XlsxCell.Text(d.DepartmentName),
                XlsxCell.Int(d.DistinctLateDays),
                XlsxCell.Int(d.WorkingDaysInMonth),
                XlsxCell.Decimal(d.CountPenalty),
                XlsxCell.Int(d.ViolationItemCount),
                XlsxCell.Int(d.TotalDelayWorkingDays),
                XlsxCell.Decimal(d.DelayPenalty),
                XlsxCell.Decimal(d.TotalPenalty)
            ]);
        }

        var detailRows = new List<XlsxCell[]>
        {
            new[]
            {
                XlsxCell.Text("Kỳ", XlsxCellStyle.Header),
                XlsxCell.Text("Số văn bản", XlsxCellStyle.Header),
                XlsxCell.Text("Khách hàng", XlsxCellStyle.Header),
                XlsxCell.Text("Chứng từ nợ", XlsxCellStyle.Header),
                XlsxCell.Text("Luồng", XlsxCellStyle.Header),
                XlsxCell.Text("Ngày bắt đầu SLA", XlsxCellStyle.Header),
                XlsxCell.Text("Hạn SLA", XlsxCellStyle.Header),
                XlsxCell.Text("Ngày hoàn tất", XlsxCellStyle.Header),
                XlsxCell.Text("Ngày nợ của phòng nợ", XlsxCellStyle.Header),
                XlsxCell.Text("Ngày chờ xác nhận", XlsxCellStyle.Header),
                XlsxCell.Text("Số ngày trễ tính KPI", XlsxCellStyle.Header),
                XlsxCell.Text("Điểm trừ II.2", XlsxCellStyle.Header),
                XlsxCell.Text("Phòng chịu lỗi", XlsxCellStyle.Header),
                XlsxCell.Text("Chuyển tiếp kỳ trước", XlsxCellStyle.Header),
                XlsxCell.Text("Loại trừ", XlsxCellStyle.Header),
                XlsxCell.Text("Ghi chú", XlsxCellStyle.Header)
            }
        };

        foreach (var p in periods)
        {
            foreach (var v in p.Violations.OrderBy(x => x.SlaDueDate))
            {
                var penalty = v.IsExcluded ? 0m : CalculateSingleItemDelayPenalty(v.DelayWorkingDays, cfg);
                int borrowerDays;
                int verifyWaitDays;

                if (v.DebtItemId == null)
                {
                    // Vi phạm bàn giao PDV -> PKT: toàn bộ ngày trễ là của phòng nợ (PDV), không phải chờ XN
                    borrowerDays = v.PdvDays;
                    verifyWaitDays = 0;
                }
                else
                {
                    var isPqlnAuto = string.Equals(v.AutoSuggestedDepartmentCode, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase);
                    borrowerDays = isPqlnAuto ? v.PqlnDays : v.PkhDays;
                    verifyWaitDays = v.PdvDays > 0
                        ? v.PdvDays
                        : (WorkflowConstants.IsSalesDept(v.AutoSuggestedDepartmentCode) ? v.PqlnDays : 0);
                }

                detailRows.Add(
                [
                    XlsxCell.Month(p.Year, p.Month),
                    XlsxCell.Text(v.DocumentNumber),
                    XlsxCell.Text(v.CustomerName),
                    XlsxCell.Text(v.ItemName),
                    XlsxCell.Text(WorkflowConstants.IsPgdInternal(v.WorkflowType) ? FormatWorkflowLabel(v.WorkflowType) : v.WorkflowType),
                    XlsxCell.Date(v.IssueDate),
                    XlsxCell.Date(v.SlaDueDate),
                    XlsxCell.Date(v.ActualCompletedDate, "Chưa hoàn tất"),
                    XlsxCell.Int(borrowerDays),
                    XlsxCell.Int(verifyWaitDays),
                    XlsxCell.Int(v.DelayWorkingDays),
                    XlsxCell.Decimal(penalty),
                    XlsxCell.Text(v.FinalDepartmentCode),
                    XlsxCell.Text(v.IsCarriedOver ? "Có" : "Không"),
                    XlsxCell.Text(v.IsExcluded ? "Có" : "Không"),
                    XlsxCell.Text(v.AdminNote ?? "")
                ]);
            }
        }

        return SimpleXlsxExporter.BuildStyledWorkbook(
        [
            new XlsxSheetSpec(
                "TongHopKPI",
                summaryRows,
                FreezeRows: 2,
                EnableAutoFilter: false,
                ColumnWidths: [14, 32, 22, 18, 22, 18, 14, 22, 16]),
            new XlsxSheetSpec(
                "ChiTietChungTuNo",
                detailRows,
                FreezeRows: 1,
                EnableAutoFilter: true,
                ColumnWidths: [10, 18, 26, 30, 16, 15, 13, 15, 18, 17, 17, 13, 14, 18, 10, 28])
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
        var docs = (await kpiRepo.GetDocumentsByIdsAsync(docIds))
            .ToDictionary(d => d.Id);

        var userCache = new Dictionary<Guid, (string Display, string? DeptCode)>();
        var deptCache = (await departments.GetAllAsync()).ToDictionary(x => x.Id, x => (string?)x.Code);
        var userById = (await users.GetAllAsync()).ToDictionary(x => x.Id);

        async Task<(string Display, string? DeptCode)?> GetUserInfoAsync(Guid? userId)
        {
            if (!userId.HasValue || userId.Value == Guid.Empty) return null;
            var uid = userId.Value;

            if (userCache.TryGetValue(uid, out var cached))
                return string.IsNullOrWhiteSpace(cached.Display) ? null : cached;

            if (!userById.TryGetValue(uid, out var u))
                u = await users.GetByIdAsync(uid);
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

            if (v.DebtItemId == null && WorkflowConstants.IsPgdInternal(doc.WorkflowType))
            {
                var counter = await GetUserInfoAsync(ToNullableGuid(doc.PdvReceiverId));
                result[v.Id] = (counter?.Display ?? "Chưa phân công cán bộ tác nghiệp")
                    + (string.IsNullOrWhiteSpace(pkhCreator?.Display) ? "" : $" · Hồ sơ PKH: {pkhCreator.Value.Display}");
            }
            else if (string.Equals(targetDept, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase))
            {
                var itemSupp = item != null ? await GetUserInfoAsync(ToNullableGuid(item.SupplementedByUserId)) : null;
                var itemCreator = item != null ? await GetUserInfoAsync(ToNullableGuid(item.CreatedByUserId)) : null;
                var pqlnReceiver = await GetUserInfoAsync(ToNullableGuid(doc.PqlnReceiverId));
                var pqlnApprover = await GetUserInfoAsync(ToNullableGuid(doc.SupPqlnApproverId));

                var pqlnOfficer =
                    (string.Equals(itemSupp?.DeptCode, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase) ? itemSupp?.Display : null)
                    ?? (string.Equals(itemCreator?.DeptCode, WorkflowConstants.DeptPqln, StringComparison.OrdinalIgnoreCase) ? itemCreator?.Display : null)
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
                    ?? (string.Equals(itemSupp?.DeptCode, WorkflowConstants.DeptPdv, StringComparison.OrdinalIgnoreCase) ? itemSupp?.Display : null)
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
