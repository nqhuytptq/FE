using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.Constants;
using DebtManagement.Shared.DTOs;
using static DebtManagement.Application.Services.DebtDocumentRules;

namespace DebtManagement.Application.Services;

public class ProgressRecordService(
    IProgressRecordRepository records,
    IDebtDocumentRepository docs,
    IDebtDocumentService documents,
    IDepartmentRepository departments,
    IUserRepository users) : IProgressRecordService
{
    private const int MaxNameLength = 255, MaxCifLength = 50, MaxNoteLength = 1000;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    public async Task<IReadOnlyList<ProgressRecordDto>> GetAllAsync(Guid userId)
    {
        await RequireViewerAsync(userId);
        return ToDtos(await records.GetAllAsync());
    }

    public async Task<IReadOnlyList<ProgressRecordDto>> GetByDocumentAsync(Guid documentId, Guid userId)
    {
        await RequireViewerAsync(userId);
        return ToDtos(await records.GetByDocumentAsync(documentId));
    }

    public async Task<IReadOnlyList<ProgressRecordLogDto>> GetLogsAsync(Guid id, Guid userId)
    {
        await RequireViewerAsync(userId);
        return (await records.GetLogsAsync(id))
            .Select(x => new ProgressRecordLogDto(x.Action, x.Detail, x.PerformedByName, x.CreatedAt)).ToList();
    }

    public async Task<int> CountNeedingAttentionAsync(Guid userId)
    {
        var (user, dept) = await GetActorAsync(users, departments, userId);
        return ProgressConstants.CanView(user.Role, dept?.Code)
            ? await records.CountActiveDueByAsync(Today.AddDays(ProgressConstants.DueSoonDays))
            : 0;
    }

    public async Task<string?> FindCustomerNameAsync(string cif, Guid userId)
    {
        await RequireManagerAsync(userId);
        return string.IsNullOrWhiteSpace(cif) ? null : await records.FindCustomerNameAsync(cif.Trim());
    }

    public Task CreateAsync(CreateProgressRecordsRequest request, Guid userId)
        => docs.ExecuteInTransactionAsync(async () =>
        {
            var user = await RequireManagerAsync(userId);
            await records.AddAsync(BuildRecords(request, user, source: null));
        });

    public Task SubmitPqlnWithProgressAsync(
        Guid documentId, string? submitNote, CreateProgressRecordsRequest request, Guid userId)
        => docs.ExecuteInTransactionAsync(async () =>
        {
            await docs.LockForUpdateAsync(documentId); // khóa trước mọi lệnh đọc để luôn thấy bản mới nhất
            var user = await RequireManagerAsync(userId);
            var source = await docs.GetDetailByIdAsync(documentId)
                ?? throw new InvalidOperationException("Hồ sơ không tồn tại.");

            // Tên khách hàng luôn theo hồ sơ nợ; CIF chỉ nhập thêm khi hồ sơ nợ chưa có.
            request.CustomerName = source.CustomerName;
            if (!string.IsNullOrWhiteSpace(source.CustomerCif)) request.CustomerCif = source.CustomerCif;
            var created = BuildRecords(request, user, source);

            await documents.PqlnSubmitSupAsync(documentId, submitNote, userId);
            await records.AddAsync(created);
        });

    public Task UpdateAsync(Guid id, UpdateProgressRecordRequest request, Guid userId)
        => ChangeAsync(id, userId, (record, _) =>
        {
            if (record.UpdatedAt != request.ExpectedUpdatedAt)
                throw new InvalidOperationException("Hồ sơ tiến độ vừa được người khác cập nhật. Vui lòng tải lại rồi sửa tiếp.");

            var (name, cif) = ValidateCustomer(request.CustomerName, request.CustomerCif);
            var line = ValidateLine(request.RecordName, request.StartDate, request.TermMonths, request.Notes);
            var dueDate = line.StartDate.AddMonths(line.TermMonths);
            var dueChanged = dueDate != record.DueDate;
            var reason = Clean(request.Reason, "Lý do");
            if (dueChanged && reason == null)
                throw new InvalidOperationException("Vui lòng nhập lý do thay đổi hạn.");

            var changes = new List<string>();
            void Track(string field, string? oldValue, string? newValue)
            {
                if (oldValue != newValue) changes.Add($"{field}: '{oldValue ?? "trống"}' → '{newValue ?? "trống"}'");
            }
            Track("Hạn", $"{record.DueDate:dd/MM/yyyy}", $"{dueDate:dd/MM/yyyy}");
            Track("Thời hạn", $"{record.TermMonths} tháng", $"{line.TermMonths} tháng");
            Track("Ngày bắt đầu", $"{record.StartDate:dd/MM/yyyy}", $"{line.StartDate:dd/MM/yyyy}");
            Track("Tên hồ sơ", record.RecordName, line.RecordName);
            Track("Khách hàng", record.CustomerName, name);
            Track("CIF", record.CustomerCif, cif);
            Track("Ghi chú", record.Notes, line.Notes);
            if (changes.Count == 0)
                throw new InvalidOperationException("Chưa có thông tin nào thay đổi.");

            var action = dueDate > record.DueDate ? "Gia hạn" : dueChanged ? "Rút ngắn hạn" : "Chỉnh sửa";
            record.CustomerName = name;
            record.CustomerCif = cif;
            record.RecordName = line.RecordName;
            record.StartDate = line.StartDate;
            record.TermMonths = line.TermMonths;
            record.DueDate = dueDate;
            record.Notes = line.Notes;
            return (action, string.Join("; ", changes) + (reason == null ? "" : $". Lý do: {reason}"));
        });

    public Task CompleteAsync(Guid id, string? note, Guid userId)
        => CloseAsync(id, ProgressConstants.StatusCompleted, "Hoàn tất", Clean(note, "Ghi chú"), userId);

    public Task CancelAsync(Guid id, string reason, Guid userId)
        => CloseAsync(id, ProgressConstants.StatusCancelled, "Hủy",
            Clean(reason, "Lý do") ?? throw new InvalidOperationException("Vui lòng nhập lý do hủy."), userId);

    private Task CloseAsync(Guid id, string status, string action, string? reason, Guid userId)
        => ChangeAsync(id, userId, (record, user) =>
        {
            record.Status = status;
            record.ClosedAt = DateTime.UtcNow;
            record.ClosedByName = user.Name;
            record.CloseReason = reason;
            return (action, reason);
        });

    private Task ChangeAsync(Guid id, Guid userId, Func<ProgressRecord, AppUser, (string Action, string? Detail)> change)
        => docs.ExecuteInTransactionAsync(async () =>
        {
            var record = await records.GetForUpdateAsync(id) // khóa trước mọi lệnh đọc khác để luôn thấy bản mới nhất
                ?? throw new InvalidOperationException("Hồ sơ tiến độ không tồn tại.");
            var user = await RequireManagerAsync(userId);
            if (record.Status != ProgressConstants.StatusActive)
                throw new InvalidOperationException("Hồ sơ tiến độ đã hoàn tất hoặc đã hủy, không cập nhật được nữa.");

            var (action, detail) = change(record, user);
            record.UpdatedAt = DateTime.UtcNow;
            await records.SaveAsync(record, NewLog(record.Id, action, detail, user));
        });

    private static List<ProgressRecord> BuildRecords(CreateProgressRecordsRequest request, AppUser user, DebtDocument? source)
    {
        var (name, cif) = ValidateCustomer(request.CustomerName, request.CustomerCif);
        if (request.Lines.Count == 0)
            throw new InvalidOperationException("Vui lòng nhập ít nhất 1 hồ sơ tiến độ.");

        return request.Lines.Select(raw =>
        {
            var line = ValidateLine(raw.RecordName, raw.StartDate, raw.TermMonths, raw.Notes);
            var record = new ProgressRecord
            {
                CustomerName = name,
                CustomerCif = cif,
                RecordName = line.RecordName,
                StartDate = line.StartDate,
                TermMonths = line.TermMonths,
                DueDate = line.StartDate.AddMonths(line.TermMonths),
                Notes = line.Notes,
                SourceDocumentId = source?.Id,
                SourceDocumentNumber = source?.DocumentNumber,
                SourceDepartmentCode = source == null ? null : GetOriginDepartmentCode(source),
                CreatedByUserId = user.Id,
                CreatedByName = user.Name
            };
            record.Logs.Add(NewLog(record.Id, "Tạo",
                $"Hạn {record.DueDate:dd/MM/yyyy} ({record.TermMonths} tháng từ {record.StartDate:dd/MM/yyyy})"
                + (source == null ? "" : $", từ hồ sơ {source.DocumentNumber}"), user));
            return record;
        }).ToList();
    }

    private static (string Name, string Cif) ValidateCustomer(string? name, string? cif)
        => (Require(name, "Tên khách hàng", MaxNameLength), Require(cif, "Mã CIF", MaxCifLength));

    private static (string RecordName, DateOnly StartDate, int TermMonths, string? Notes) ValidateLine(
        string? recordName, DateOnly startDate, int termMonths, string? notes)
    {
        var name = Require(recordName, "Tên hồ sơ tiến độ", MaxNameLength);
        if (!ProgressConstants.TermOptions.Contains(termMonths))
            throw new InvalidOperationException($"Vui lòng chọn thời hạn cho \"{name}\".");
        if (startDate.Year is < 2000 or > 2100)
            throw new InvalidOperationException($"Ngày bắt đầu của \"{name}\" không hợp lệ.");
        return (name, startDate, termMonths, Clean(notes, "Ghi chú"));
    }

    private static string Require(string? value, string label, int maxLength)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0) throw new InvalidOperationException($"Vui lòng nhập {label}.");
        if (text.Length > maxLength) throw new InvalidOperationException($"{label} tối đa {maxLength} ký tự.");
        return text;
    }

    private static string? Clean(string? value, string label)
        => string.IsNullOrWhiteSpace(value) ? null : Require(value, label, MaxNoteLength);

    private static ProgressRecordLog NewLog(Guid recordId, string action, string? detail, AppUser user) => new()
    {
        ProgressRecordId = recordId,
        Action = action,
        Detail = detail is { Length: > 4000 } ? detail[..3997] + "..." : detail,
        PerformedByUserId = user.Id,
        PerformedByName = user.Name
    };

    private async Task RequireViewerAsync(Guid userId)
    {
        var (user, dept) = await GetActorAsync(users, departments, userId);
        if (!ProgressConstants.CanView(user.Role, dept?.Code))
            throw new UnauthorizedAccessException("Bạn không có quyền xem Hồ sơ tiến độ.");
    }

    private async Task<AppUser> RequireManagerAsync(Guid userId)
    {
        var (user, dept) = await GetActorAsync(users, departments, userId);
        if (!ProgressConstants.CanManage(user.Role, dept?.Code))
            throw new UnauthorizedAccessException("Chỉ nhân viên PQLN mới được tạo và cập nhật Hồ sơ tiến độ.");
        return user;
    }

    // Đang theo dõi xếp trước theo hạn gần nhất, đã đóng xếp sau theo ngày đóng mới nhất.
    private static List<ProgressRecordDto> ToDtos(IEnumerable<ProgressRecord> source)
    {
        var today = Today;
        return source
            .OrderBy(x => x.Status != ProgressConstants.StatusActive)
            .ThenBy(x => x.Status == ProgressConstants.StatusActive ? x.DueDate : default)
            .ThenByDescending(x => x.ClosedAt)
            .ThenBy(x => x.CustomerName, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new ProgressRecordDto(
                x.Id, x.CustomerName, x.CustomerCif, x.RecordName, x.StartDate, x.TermMonths, x.DueDate, x.Notes,
                x.Status, ProgressConstants.StateOf(x.Status, x.DueDate, today), x.DueDate.DayNumber - today.DayNumber,
                x.SourceDocumentId, x.SourceDocumentNumber, x.SourceDepartmentCode,
                x.CreatedByName, x.CreatedAt, x.UpdatedAt, x.ClosedAt, x.ClosedByName, x.CloseReason))
            .ToList();
    }
}
