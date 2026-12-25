using DebtManagement.Application.Services;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.DTOs;

Console.OutputEncoding = System.Text.Encoding.UTF8;

const string Standard = "pkh_pqln_pdv", Direct = "pkh_pdv", PkhPqln = "pkh_pqln";

var depts = new FakeDepts();
var users = new FakeUsers(depts);
var khdn = depts.Add("KHDN");
depts.Add("PKH");
var pqln = depts.Add("PQLN");
var pdv = depts.Add("PDV");
depts.Add("PKT");
var nv = users.Add("nvKHDN", "staff", khdn);
var sup = users.Add("supKHDN", "manager", khdn);
var ql = users.Add("nvPQLN", "staff", pqln);
var dv = users.Add("nvPDV", "staff", pdv);
var admin = users.Add("admin", "admin", null);

var settings = new FakeSettings(); // mặc định đang bật chuyển PKT; phần cuối kiểm tra khi tắt

var failed = 0;
void Check(string name, string expected, string actual)
{
    var ok = expected == actual;
    if (!ok) failed++;
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}{(ok ? "" : $"\n       mong đợi: {expected}\n       thực tế : {actual}")}");
}

// ---------- KPI: tháng 11/2026, PDV đi bút toán thứ Hai 02/11 ----------
DateTime Day(int d, int month = 11) => new(2026, month, d, 3, 0, 0, DateTimeKind.Utc);

DebtItem Item(string name, Department from, Department to, DateTime? supplemented, bool verified = true) => new()
{
    ItemName = name,
    SourceDepartment = from, SourceDepartmentId = from.Id,
    TargetDepartment = to, TargetDepartmentId = to.Id,
    IsSupplemented = supplemented != null, SupplementedAt = supplemented,
    IsVerifiedByPqln = supplemented != null && verified && to == pqln,
    IsVerifiedByPdv = supplemented != null && verified && to == pdv
};

// Kết quả: "chứng từ:phòng:ngày bắt đầu-hạn:số ngày trễ"
async Task<string> Kpi(string wf, DateTime? transfer, int month, params DebtItem[] items)
{
    var doc = new DebtDocument
    {
        DocumentNumber = "HS", CustomerName = "KH", WorkflowType = wf, IssueDate = new(2026, 11, 2),
        EntryPostedAt = Day(2), PqlnApprovedAt = Day(2), PktTransferredAt = transfer,
        CreatedByUser = nv, CreatedByUserId = nv.Id,
        Status = transfer != null ? DocumentStatus.PktPendingReceive : DocumentStatus.PdvEntryApproved
    };
    foreach (var i in items) doc.DebtItems.Add(i);
    var repo = new FakeKpi { L = new() { doc } };
    var service = new KpiCalculationService(repo, new WorkingCalendarService(repo, users), users, depts, settings);
    var period = await service.CalculateOrRefreshPeriodAsync(2026, month, admin.Id);
    return string.Join(" | ", period.Violations
        .OrderBy(v => v.DebtItemId == null).ThenBy(v => v.ItemName, StringComparer.Ordinal)
        .Select(v => $"{(v.DebtItemId == null ? "PKT" : v.ItemName.Split(' ')[0])}:{v.FinalDepartmentCode}:{v.IssueDate:dd/MM}-{v.SlaDueDate:dd/MM}:{v.DelayWorkingDays}"));
}

Check("Chuẩn: 3 chứng từ PKH, PQLN tính từ chứng từ cuối, PDV tính từ khi đủ bộ",
    "ct3:KHDN:02/11-10/11:2 | tb:PQLN:12/11-17/11:2 | PKT:PDV:19/11-24/11:1",
    await Kpi(Standard, Day(25), 11, Item("ct1", khdn, pqln, Day(4)), Item("ct2", khdn, pqln, Day(6)), Item("ct3", khdn, pqln, Day(12)), Item("tb", pqln, pdv, Day(19))));
Check("Chuẩn: PKH đúng hạn, PQLN trả trong 3 ngày -> không ai trễ", "",
    await Kpi(Standard, Day(12), 11, Item("ct1", khdn, pqln, Day(9)), Item("tb", pqln, pdv, Day(11))));
Check("Chuẩn: PKH còn thiếu 1 chứng từ -> chỉ PKH chịu lỗi", "ct2:KHDN:02/11-10/11:14",
    await Kpi(Standard, null, 11, Item("ct1", khdn, pqln, Day(4)), Item("ct2", khdn, pqln, null), Item("tb", pqln, pdv, null)));
Check("Chuẩn: PQLN chưa xác nhận không làm PKH bị trễ, đồng hồ PQLN vẫn chạy", "tb:PQLN:04/11-09/11:15",
    await Kpi(Standard, null, 11, Item("ct1", khdn, pqln, Day(4), verified: false), Item("tb", pqln, pdv, null)));
Check("Chuẩn: PQLN còn thiếu 1 chứng từ -> chưa tính PDV", "tb2:PQLN:04/11-09/11:15",
    await Kpi(Standard, null, 11, Item("ct1", khdn, pqln, Day(4)), Item("tb1", pqln, pdv, Day(5)), Item("tb2", pqln, pdv, null)));
Check("Chuẩn: PKH trả trước bút toán -> PQLN tính từ ngày bút toán", "tb:PQLN:02/11-05/11:1",
    await Kpi(Standard, Day(9), 11, Item("ct1", khdn, pqln, Day(30, 10)), Item("tb", pqln, pdv, Day(6))));
Check("Chuẩn: không có chứng từ nợ -> PDV tính từ ngày bút toán", "PKT:PDV:02/11-05/11:2",
    await Kpi(Standard, Day(9), 11));
Check("Chuẩn: PKH trả sang tháng 12 -> tháng 11 PQLN không có lỗi", "ct1:KHDN:02/11-10/11:14",
    await Kpi(Standard, null, 11, Item("ct1", khdn, pqln, Day(3, 12)), Item("tb", pqln, pdv, null)));

Check("Chuẩn: chờ PQLN xác nhận chứng từ PKH -> chưa tính PDV", "",
    await Kpi(Standard, null, 11, Item("ct1", khdn, pqln, Day(4), verified: false)));
var lateVerified = Item("ct1", khdn, pqln, Day(4));
lateVerified.PqlnVerifiedAt = Day(16);
Check("Chuẩn: PQLN xác nhận muộn -> PDV tính từ ngày PQLN xác nhận", "PKT:PDV:16/11-19/11:1",
    await Kpi(Standard, Day(20), 11, lateVerified));

// Chuyển thẳng PDV: lỗi của PKH giữ nguyên, thêm hạn PDV chọn nơi lưu / chuyển PKT. PKH-PQLN giữ nguyên hoàn toàn.
Check("Chuyển thẳng PDV: PKH giữ nguyên, PDV chưa chọn nơi lưu bị tính trễ", "a:KHDN:02/11-13/11:3 | b:KHDN:02/11-13/11:11 | PKT:PDV:18/11-23/11:5",
    await Kpi(Direct, null, 11, Item("a", khdn, pdv, Day(18)), Item("b", khdn, pdv, Day(4), verified: false)));
Check("PKH-PQLN: giữ nguyên", "a:KHDN:02/11-10/11:6 | b:KHDN:02/11-10/11:14",
    await Kpi(PkhPqln, null, 11, Item("a", khdn, pqln, Day(18)), Item("b", khdn, pqln, Day(4), verified: false)));

// PKH bổ sung thứ Hai 09/11 -> hạn của PDV là thứ Năm 12/11
async Task<string> Storage(DocumentStatus status, DateTime? transfer, DateTime? stored, bool hadChoice = true, DateTime? supplemented = null, int month = 11)
{
    var doc = new DebtDocument
    {
        DocumentNumber = "HS", CustomerName = "KH", WorkflowType = Direct, IssueDate = new(2026, 11, 2), EntryPostedAt = Day(2),
        CreatedByUser = nv, CreatedByUserId = nv.Id, Status = status, PktTransferredAt = transfer, CompletedAt = Day(9),
        PktConfirmedAt = status == DocumentStatus.Completed && stored == null && hadChoice ? transfer : null
    };
    doc.DebtItems.Add(Item("a", khdn, pdv, supplemented ?? Day(9)));
    if (hadChoice) doc.History.Add(new() { Action = CirculationAction.Completed, StatusAfter = DocumentStatus.PdvPendingTransferPkt, CreatedAt = Day(9) });
    if (stored != null) doc.History.Add(new() { Action = CirculationAction.Completed, StatusAfter = DocumentStatus.Completed, CreatedAt = stored.Value });
    var repo = new FakeKpi { L = new() { doc } };
    var kpi = new KpiCalculationService(repo, new WorkingCalendarService(repo, users), users, depts, settings);
    var period = await kpi.CalculateOrRefreshPeriodAsync(2026, month, admin.Id);
    return string.Join(" | ", period.Violations.Select(v =>
        $"{v.FinalDepartmentCode} hạn {v.SlaDueDate:dd/MM} trễ {v.DelayWorkingDays} ({v.ItemName})"));
}
const string Choice = "(Chậm xác nhận / chọn nơi lưu hồ sơ)", Transfer = "(Chậm bàn giao hồ sơ sang PKT)";
Check("PKH-PDV: lưu tại PDV trong hạn -> không trừ", "", await Storage(DocumentStatus.Completed, null, Day(12)));
Check("PKH-PDV: lưu tại PDV quá hạn -> tính tới ngày chọn rồi dừng", $"PDV hạn 12/11 trễ 2 {Choice}", await Storage(DocumentStatus.Completed, null, Day(16)));
Check("PKH-PDV: đã chọn lưu tháng 11 -> tháng 12 không tính tiếp", "", await Storage(DocumentStatus.Completed, null, Day(16), month: 12));
Check("PKH-PDV: chưa chọn -> trễ tăng tới cuối kỳ", $"PDV hạn 12/11 trễ 12 {Choice}", await Storage(DocumentStatus.PdvPendingTransferPkt, null, null));
Check("PKH-PDV: chuyển PKT trong hạn", "", await Storage(DocumentStatus.PktPendingReceive, Day(12), null));
Check("PKH-PDV: chuyển PKT quá hạn", $"PDV hạn 12/11 trễ 1 {Transfer}", await Storage(DocumentStatus.Completed, Day(13), null));
Check("PKH-PDV: PKT từ chối, chưa xử lý -> tính như chưa bàn giao", $"PDV hạn 12/11 trễ 12 {Transfer}", await Storage(DocumentStatus.PktRejected, Day(11), null));
Check("PKH-PDV: PKT từ chối rồi lưu tại PDV -> tính tới ngày chọn", $"PDV hạn 12/11 trễ 3 {Choice}", await Storage(DocumentStatus.Completed, Day(11), Day(17)));
Check("PKH-PDV: hồ sơ cũ tự hoàn tất -> không tính", "", await Storage(DocumentStatus.Completed, null, Day(27), hadChoice: false));
Check("PKH-PDV: đủ chứng từ trước bút toán -> tính từ ngày bút toán", $"PDV hạn 05/11 trễ 1 {Choice}",
    await Storage(DocumentStatus.Completed, null, Day(6), supplemented: Day(30, 10)));

// ---------- Chiều nợ: luồng tiêu chuẩn PKH chỉ nợ PQLN ----------
var docs = new FakeDocs(depts, users);
var audit = new DocumentAuditService(docs);
var service = new DebtDocumentService(docs, depts, users, audit,
    new DebtWorkflowService(docs, depts, users, audit, settings),
    new DebtItemVerificationService(docs, depts, users, audit, settings), settings);

async Task<Guid> Create(string wf) => (await service.CreateAsync(new CreateDebtDocumentRequest
{
    CustomerName = "KH", WorkflowType = wf, HasDebtDocuments = true,
    DebtItems = new() { new() { ItemName = "A", TargetDepartmentCode = "PDV" } }
}, nv.Id)).Id;
string Targets(Guid id) => string.Join(",", docs.L[id].DebtItems.OrderBy(i => i.ItemName)
    .Select(i => $"{i.ItemName}>{depts.L.Find(d => d.Id == i.TargetDepartmentId).Code}"));

var std = await Create(Standard);
Check("Tạo hồ sơ chuẩn, gửi chiều nợ PDV -> về PQLN", "A>PQLN", Targets(std));
await service.AddDebtItemsAsync(std, new AddDebtItemsRequest(new() { new() { ItemName = "B", TargetDepartmentCode = "PDV" } }, null), nv.Id);
await service.UpdateDebtItemAsync(std, docs.L[std].DebtItems.First().Id, new UpdateDebtItemRequest("A", 1, null, "PDV"), nv.Id);
Check("Thêm / sửa chứng từ với chiều nợ PDV -> về PQLN", "A>PQLN,B>PQLN", Targets(std));

var switched = await Create(Direct);
Check("Luồng chuyển thẳng vẫn nợ PDV", "A>PDV", Targets(switched));
await service.UpdateAsync(switched, new UpdateDebtDocumentRequest { CustomerName = "KH", WorkflowType = Standard, HasDebtDocuments = true }, nv.Id);
Check("Đổi từ chuyển thẳng sang chuẩn -> về PQLN", "A>PQLN", Targets(switched));

docs.L[std].DebtItems.First().TargetDepartmentId = pdv.Id; // hồ sơ tạo trước khi có quy tắc
await service.PkhSupApproveAsync(std, null, sup.Id);
Check("SUP duyệt hồ sơ cũ còn nợ PDV -> về PQLN", "A>PQLN,B>PQLN", Targets(std));

await service.PqlnTakeOwnershipAsync(std, ql.Id);
await service.AddDebtItemsAsync(std, new AddDebtItemsRequest(new() { new() { ItemName = "TB" } }, null), ql.Id);
Check("PQLN thêm chứng từ -> vẫn nợ PDV", "A>PQLN,B>PQLN,TB>PDV", Targets(std));

// ---------- PQLN chỉ trả PDV sau khi xác nhận đủ chứng từ PKH ----------
Guid ItemId(Guid id, string name) => docs.L[id].DebtItems.First(i => i.ItemName == name).Id;
async Task<string> Try(Func<Task> action)
{
    try { await action(); return "OK"; }
    catch (InvalidOperationException e) { return e.Message[(e.Message.IndexOf("Còn thiếu") is var i && i >= 0 ? i : 0)..]; }
}
Task Supplement(Guid id, Guid user, params string[] names) =>
    service.SupplementItemsAsync(id, new SupplementItemsRequest(names.Select(n => ItemId(id, n)).ToList(), null), user);
Task Verify(Guid id, Guid user, params string[] names) =>
    service.VerifySupplementItemsAsync(id, new VerifySupplementItemsRequest(names.Select(n => ItemId(id, n)).ToList()), user);

Check("PKH chưa bổ sung -> chặn PQLN trả PDV", "Còn thiếu: A (chưa bổ sung), B (chưa bổ sung)",
    await Try(() => Supplement(std, ql.Id, "TB")));
await Supplement(std, nv.Id, "A", "B");
await Verify(std, ql.Id, "A");
Check("PQLN mới xác nhận 1/2 -> vẫn chặn", "Còn thiếu: B (chờ PQLN xác nhận)",
    await Try(() => Supplement(std, ql.Id, "TB")));
Check("Lần bị chặn không ghi nhận bổ sung", "False", docs.L[std].DebtItems.First(i => i.ItemName == "TB").IsSupplemented.ToString());
await service.RejectSupplementItemAsync(std, ItemId(std, "B"), new RejectSupplementItemRequest("sai mẫu"), ql.Id);
Check("PQLN từ chối B -> vẫn chặn", "Còn thiếu: B (chưa bổ sung)", await Try(() => Supplement(std, ql.Id, "TB")));

// PQLN chuyển hồ sơ, PDV đi bút toán khi còn nợ, rồi trả nốt chứng từ
await service.PqlnSubmitSupAsync(std, null, ql.Id);
await service.PdvTakeOwnershipAsync(std, dv.Id);
await service.PdvPostEntryAsync(std, null, dv.Id);
await Supplement(std, nv.Id, "B");
await Verify(std, ql.Id, "B");
Check("Đã xác nhận đủ -> PQLN trả được PDV", "OK", await Try(() => Supplement(std, ql.Id, "TB")));
await Verify(std, dv.Id, "TB");
Check("Đủ bộ -> hồ sơ chờ PDV chuyển PKT", DocumentStatus.PdvPendingTransferPkt.ToString(), docs.L[std].Status.ToString());

var old = await Create(Standard); // hồ sơ cũ: PKH nợ thẳng PDV, PQLN không xác nhận được nên không chặn
await service.PkhSupApproveAsync(old, null, sup.Id);
docs.L[old].DebtItems.First().TargetDepartmentId = pdv.Id;
await service.PqlnTakeOwnershipAsync(old, ql.Id);
await service.AddDebtItemsAsync(old, new AddDebtItemsRequest(new() { new() { ItemName = "TB" } }, null), ql.Id);
Check("Hồ sơ cũ PKH nợ thẳng PDV -> không chặn PQLN", "OK", await Try(() => Supplement(old, ql.Id, "TB")));

// ---------- Nút "+": PQLN mượn chứng từ PKH ----------
string PqlnItems(Guid id) => string.Join(",", docs.L[id].DebtItems.Where(i => i.SourceDepartmentId == pqln.Id)
    .OrderBy(i => i.ItemName, StringComparer.Ordinal).Select(i => $"{i.ItemName}x{i.Quantity}{(i.BorrowedFromItemId != null ? "(mượn)" : "")}"));
async Task<Guid> AtPqln(params string[] names)
{
    var id = (await service.CreateAsync(new CreateDebtDocumentRequest
    {
        CustomerName = "KH", WorkflowType = Standard, HasDebtDocuments = true,
        DebtItems = names.Select(n => new CreateDebtItemRequest { ItemName = n }).ToList()
    }, nv.Id)).Id;
    await service.PkhSupApproveAsync(id, null, sup.Id);
    await service.PqlnTakeOwnershipAsync(id, ql.Id);
    return id;
}
Task Edit(Guid id, string wf) =>
    service.UpdateAsync(id, new UpdateDebtDocumentRequest { CustomerName = "KH", WorkflowType = wf, HasDebtDocuments = true }, nv.Id);

var b = await AtPqln("ct1", "ct2", "ct3");
await service.BorrowDebtItemAsync(b, ItemId(b, "ct1"), ql.Id);
await service.BorrowDebtItemAsync(b, ItemId(b, "ct2"), ql.Id);
await service.AddDebtItemsAsync(b, new AddDebtItemsRequest(new() { new() { ItemName = "tay" } }, null), ql.Id);
Check("Mượn ct1, ct2 và nhập tay 1 chứng từ", "ct1x1(mượn),ct2x1(mượn),tayx1", PqlnItems(b));
Check("Mượn trùng -> chặn", "Chứng từ 'ct1' đã có trong danh sách PQLN nợ PDV.",
    await Try(() => service.BorrowDebtItemAsync(b, docs.L[b].DebtItems.First(i => i.ItemName == "ct1" && i.BorrowedFromItemId == null).Id, ql.Id)));
var copy = docs.L[b].DebtItems.First(i => i.ItemName == "ct1" && i.BorrowedFromItemId != null);
Check("Không sửa riêng được bản mượn", "True",
    (await Try(() => service.UpdateDebtItemAsync(b, copy.Id, new UpdateDebtItemRequest("khác"), ql.Id))).StartsWith("Chứng từ này theo chứng từ gốc").ToString());
Check("Hồ sơ PQLN nhìn thấy có liên kết", "2",
    (await service.GetByIdAsync(b, ql.Id)).DebtItems.Count(i => i.BorrowedFromItemId != null).ToString());
Check("PKH không bị che tên chứng từ của mình trong lịch sử", "True",
    (await service.GetByIdAsync(b, nv.Id)).CirculationHistory.Any(h => h.Notes != null && h.Notes.StartsWith("NV PQLN ghi nhận nợ PDV theo chứng từ ") && h.Notes.Contains("ct1")).ToString());

// Trả về PKH: sửa / xóa bản gốc thì bản mượn theo
await service.ReturnByCodeAsync(b, "KHDN", "sai", ql.Id);
await service.UpdateDebtItemAsync(b, ItemId(b, "ct1"), new UpdateDebtItemRequest("ct1b", 5), nv.Id);
await service.DeleteDebtItemAsync(b, docs.L[b].DebtItems.First(i => i.ItemName == "ct2" && i.BorrowedFromItemId == null).Id, nv.Id);
Check("PKH sửa ct1, xóa ct2 -> bản mượn theo", "ct1bx5(mượn),tayx1", PqlnItems(b));
Check("Còn chứng từ nhập tay -> chặn đổi luồng", "True", (await Try(() => Edit(b, Direct))).Contains("tay").ToString());

// Chuyển PDV: ghi lịch sử chứng từ không mượn
await service.ResubmitPkhAsync(b, null, nv.Id);
await service.PkhSupApproveAsync(b, null, sup.Id);
await service.PqlnTakeOwnershipAsync(b, ql.Id);
await service.PqlnSubmitSupAsync(b, null, ql.Id);
Check("Lịch sử ghi chứng từ PQLN không mượn", "True",
    docs.L[b].History.Any(h => h.Notes != null && h.Notes.Contains("không nợ PDV: ct3")).ToString());
async Task<string> Denied(Func<Task> action)
{
    try { await action(); return "OK"; } catch (UnauthorizedAccessException) { return "chặn"; }
}
await service.PdvTakeOwnershipAsync(b, dv.Id);
await service.PdvPostEntryAsync(b, null, dv.Id);
await service.BorrowDebtItemAsync(b, ItemId(b, "ct3"), ql.Id);
Check("Đã đi bút toán, PKH còn nợ -> vẫn mượn được", "ct1bx5(mượn),ct3x1(mượn),tayx1", PqlnItems(b));
Check("Lịch sử ghi rõ mượn bổ sung", "True", docs.L[b].History.Any(h => h.Notes != null && h.Notes.Contains("ghi nhận sau khi")).ToString());
Check("Mượn sau khi chuyển -> PQLN không tự gỡ được", "chặn",
    await Denied(() => service.DeleteDebtItemAsync(b, docs.L[b].DebtItems.First(i => i.ItemName == "ct3" && i.BorrowedFromItemId != null).Id, ql.Id)));

var e = await AtPqln("y");
await service.PqlnSubmitSupAsync(e, null, ql.Id);
await service.PdvTakeOwnershipAsync(e, dv.Id);
await service.PdvPostEntryAsync(e, null, dv.Id);
Check("Người không phụ trách -> không mượn được", "chặn", await Denied(() => service.BorrowDebtItemAsync(e, ItemId(e, "y"), dv.Id)));
await Supplement(e, nv.Id, "y");
await Verify(e, ql.Id, "y");
Check("Hồ sơ đã đủ chứng từ -> không mượn thêm được", "chặn", await Denied(() => service.BorrowDebtItemAsync(e, ItemId(e, "y"), ql.Id)));

var c = await AtPqln("x");
settings.Multiple = false;
await service.BorrowDebtItemAsync(c, ItemId(c, "x"), ql.Id);
Check("Chế độ 1 chứng từ vẫn mượn được", "xx1(mượn)", PqlnItems(c));
settings.Multiple = true;
await service.DeleteDebtItemAsync(c, docs.L[c].DebtItems.First(i => i.BorrowedFromItemId != null).Id, ql.Id);
Check("PQLN gỡ bản mượn, bản gốc còn nguyên", "|x>PQLN", PqlnItems(c) + "|" + Targets(c));
await service.BorrowDebtItemAsync(c, ItemId(c, "x"), ql.Id);
await service.ReturnByCodeAsync(c, "KHDN", "sai", ql.Id);
await Edit(c, Direct);
Check("Đổi luồng -> tự gỡ bản mượn", "", PqlnItems(c));

Check("KPI: ct3 không mượn vẫn giữ mốc PQLN tới ngày 12, tính lỗi từng chứng từ",
    "ct3:KHDN:02/11-10/11:2 | m1:PQLN:12/11-17/11:2 | m2:PQLN:12/11-17/11:1 | PKT:PDV:19/11-24/11:4",
    await Kpi(Standard, null, 11, Item("ct1", khdn, pqln, Day(4)), Item("ct2", khdn, pqln, Day(4)), Item("ct3", khdn, pqln, Day(12)),
        Item("m1", pqln, pdv, Day(19)), Item("m2", pqln, pdv, Day(18))));

// ---------- Ví dụ chấm điểm KPI: 6 hồ sơ trong tháng 11/2026 (21 ngày làm việc) ----------
// Cấu hình: trừ tối đa 0,25 điểm/tháng theo số ngày phát sinh nợ; 0,01 điểm cho mỗi 5 ngày trễ (chia theo tỷ lệ).
DebtDocument Doc(string no, string wf, DateTime start, DateTime? transfer, params DebtItem[] items)
{
    var doc = new DebtDocument
    {
        DocumentNumber = no, CustomerName = "KH", WorkflowType = wf, IssueDate = new(2026, 11, 2),
        EntryPostedAt = wf == PkhPqln ? null : start, PqlnApprovedAt = start, PktTransferredAt = transfer,
        CreatedByUser = nv, CreatedByUserId = nv.Id, Status = DocumentStatus.Completed
    };
    foreach (var i in items) doc.DebtItems.Add(i);
    return doc;
}
async Task<KpiPeriodDetailDto> Score(int month, params DebtDocument[] list)
{
    var repo = new FakeKpi
    {
        L = list.ToList(),
        c = new KpiConfig
        {
            MonthlyMaxCountPenalty = 0.25m, DelayPenaltyRate = 0.01m, DelayCycleDays = 5, DelayRoundingMode = "Linear",
            SlaPkhToPqlnDays = 6, SlaPkhToPdvDays = 6, SlaPqlnToPdvDays = 3, SlaPdvToPktDays = 3
        }
    };
    var kpi = new KpiCalculationService(repo, new WorkingCalendarService(repo, users), users, depts, settings);
    var period = await kpi.CalculateOrRefreshPeriodAsync(2026, month, admin.Id);
    Console.WriteLine($"\n  Kỳ {month}/2026");
    foreach (var v in period.Violations.OrderBy(v => v.DocumentNumber))
        Console.WriteLine($"    {v.DocumentNumber} | {v.FinalDepartmentCode,-4} | {v.ItemName} | tính từ {v.IssueDate:dd/MM} | hạn {v.SlaDueDate:dd/MM} | trễ {v.DelayWorkingDays} ngày{(v.IsCarriedOver ? " | chuyển kỳ" : "")}");
    return period;
}
string Line(KpiPeriodDetailDto period, string code)
{
    var s = period.DepartmentScores.First(x => x.DepartmentCode == code);
    return FormattableString.Invariant($"{s.DistinctLateDays} ngày nợ -{s.CountPenalty:0.0000}; {s.TotalDelayWorkingDays} ngày trễ -{s.DelayPenalty:0.0000}; tổng -{s.TotalPenalty:0.0000}");
}
DebtDocument[] sample =
[
    Doc("HS1", Standard, Day(2), Day(25), Item("ct1", khdn, pqln, Day(4)), Item("ct2", khdn, pqln, Day(6)), Item("ct3", khdn, pqln, Day(12)),
        Item("m1", pqln, pdv, Day(19)), Item("m2", pqln, pdv, Day(18))),
    Doc("HS2", Standard, Day(3), Day(23), Item("ct", khdn, pqln, Day(16)), Item("m", pqln, pdv, Day(18))),
    Doc("HS3", Direct, Day(4), null, Item("ct", khdn, pdv, Day(17))),
    Doc("HS4", PkhPqln, Day(3), null, Item("ct", khdn, pqln, Day(12))),
    Doc("HS5", Standard, Day(9), Day(9, 12), Item("ct", khdn, pqln, Day(10)), Item("m", pqln, pdv, Day(4, 12))),
    Doc("HS6", Standard, Day(5), Day(18))
];
var nov = await Score(11, sample);
Check("Điểm T11 phòng KH", "3 ngày nợ -0.0357; 9 ngày trễ -0.0180; tổng -0.0537", Line(nov, "KHDN"));
Check("Điểm T11 PQLN", "2 ngày nợ -0.0238; 14 ngày trễ -0.0280; tổng -0.0518", Line(nov, "PQLN"));
Check("Điểm T11 PDV", "2 ngày nợ -0.0238; 7 ngày trễ -0.0140; tổng -0.0378", Line(nov, "PDV"));
var dec = await Score(12, sample);
Check("Điểm T12 PQLN: nợ chuyển kỳ chỉ trừ số ngày trễ", "0 ngày nợ -0.0000; 4 ngày trễ -0.0080; tổng -0.0080", Line(dec, "PQLN"));

// ---------- Hạn bổ sung trên báo cáo SUP: phải trùng với hạn KPI ----------
var dueCfg = new KpiConfig { SlaPkhToPqlnDays = 6, SlaPkhToPdvDays = 6, SlaPqlnToPdvDays = 3 };
var dueCalendar = new WorkingCalendarService(new FakeKpi(), users);
Dictionary<Guid, DebtDueInfo> Due(DebtDocument doc, DateOnly today)
    => DebtItemSlaCalculator.BuildDueInfos(doc, dueCfg, dueCalendar, new Dictionary<DateOnly, bool>(), pqln.Id, pdv.Id, today);
DebtDocument DueDoc(string wf, DateTime? start, DocumentStatus status, params DebtItem[] items)
{
    var doc = new DebtDocument
    {
        DocumentNumber = "HAN", CustomerName = "KH", WorkflowType = wf, IssueDate = new(2026, 12, 1), Status = status,
        EntryPostedAt = wf == PkhPqln ? null : start, PqlnApprovedAt = wf == PkhPqln ? start : null,
        CreatedByUser = nv, CreatedByUserId = nv.Id
    };
    foreach (var i in items) doc.DebtItems.Add(i);
    return doc;
}
string DueLine(DebtDocument doc, DebtItem item, int day)
{
    var x = Due(doc, new DateOnly(2026, 12, day))[item.Id];
    return $"{x.DueDate:dd/MM} | {x.FullText}";
}

DebtItem c1 = Item("ct1", khdn, pqln, Day(4, 12)), c2 = Item("ct2", khdn, pqln, null), c3 = Item("ct3", khdn, pqln, null), m1 = Item("m", pqln, pdv, null);
var chain = DueDoc(Standard, null, DocumentStatus.PdvReceived, c1, c2, c3, m1);
Check("Hạn: chưa đi bút toán", " | Chưa tính hạn — Chờ PDV đi bút toán", DueLine(chain, m1, 4));
chain.EntryPostedAt = Day(1, 12);
Check("Hạn: PKH còn hạn", "09/12 | Còn 3 ngày", DueLine(chain, c2, 4));
Check("Hạn: PKH sắp đến hạn", "09/12 | Sắp đến hạn · Còn 1 ngày", DueLine(chain, c2, 8));
Check("Hạn: PQLN chờ PKH 1/3", " | Chưa tính hạn — Chờ PKH bổ sung (1/3) · Hạn PKH 09/12/2026", DueLine(chain, m1, 4));
Check("Hạn: PQLN chờ PKH đang trễ", " | Chưa tính hạn — Chờ PKH bổ sung (1/3) · PKH trễ 2 ngày", DueLine(chain, m1, 11));
void Supply(DebtItem i, int day, bool ok) { i.IsSupplemented = true; i.SupplementedAt = Day(day, 12); i.IsVerifiedByPqln = ok; }
Supply(c2, 8, true); Supply(c3, 9, false);
Check("Hạn: PKH đủ 09/12, chưa xác nhận hết", "14/12 | Sắp đến hạn · Còn 2 ngày — Hạn có thể đổi nếu trả lại PKH", DueLine(chain, m1, 10));
Check("Hạn: chứng từ PKH chờ xác nhận", "09/12 | Đúng hạn — Đã bổ sung, chờ xác nhận", DueLine(chain, c3, 10));
c3.IsSupplemented = false; c3.SupplementedAt = null;
Check("Hạn: PQLN trả lại ct3 -> chờ lại", " | Chưa tính hạn — Chờ PKH bổ sung (2/3) · PKH trễ 1 ngày", DueLine(chain, m1, 10));
Supply(c3, 11, true);
Check("Hạn: PKH bổ sung lại 11/12, đã xác nhận", "16/12 | Đến hạn hôm nay", DueLine(chain, m1, 16));
Check("Hạn: PQLN quá hạn", "16/12 | Trễ 2 ngày", DueLine(chain, m1, 18));
Check("Hạn: PKH bổ sung trễ", "09/12 | Trễ 2 ngày", DueLine(chain, c3, 18));
var fri = Item("x", khdn, pqln, null);
Check("Hạn thứ Sáu, xem vào thứ Bảy", "18/12 | Đã qua hạn", DueLine(DueDoc(Standard, Day(10, 12), DocumentStatus.PdvEntryApproved, fri), fri, 19));
var noStart = Item("x", khdn, pqln, null);
Check("PKH-PQLN thiếu ngày hoàn tất (hồ sơ cũ)", " | Chưa tính hạn — Thiếu ngày PQLN hoàn tất xử lý",
    DueLine(DueDoc(PkhPqln, null, DocumentStatus.PqlnApproved, noStart), noStart, 18));

// Đối chiếu trực tiếp với KPI trên bộ hồ sơ mẫu tháng 11
var novEnd = new DateOnly(2026, 11, 30);
var sampleDue = sample.SelectMany(d => Due(d, novEnd)).ToDictionary(x => x.Key, x => x.Value);
var kpiItems = nov.Violations.Where(v => v.DebtItemId != null).ToList();
Check("Báo cáo SUP và KPI cùng hạn cho mọi chứng từ trễ", $"{kpiItems.Count} khớp",
    $"{kpiItems.Count(v => sampleDue[v.DebtItemId.Value].DueDate == v.SlaDueDate)} khớp");
Check("Không chứng từ nào báo cáo ghi trễ mà KPI bỏ sót", $"{kpiItems.Count}", $"{sampleDue.Values.Count(x => x.LateDays > 0)}");

// ---------- Xuất Excel danh sách hồ sơ: chỉ lấy hạn của chứng từ người xem được thấy ----------
var exportOwed = Item("PKH nợ", khdn, pqln, Day(3), verified: true);
var exportBorrowed = Item("PQLN nợ", pqln, pdv, null);
var exportDoc = new DebtDocument
{
    DocumentNumber = "XUAT", CustomerName = "KH", WorkflowType = Standard, IssueDate = new(2026, 11, 2), EntryPostedAt = Day(2),
    CreatedByUserId = nv.Id, PqlnReceiverId = ql.Id, PdvReceiverId = dv.Id, CurrentDepartmentId = pdv.Id, Status = DocumentStatus.PdvEntryApproved
};
exportDoc.DebtItems.Add(exportOwed);
exportDoc.DebtItems.Add(exportBorrowed);
docs.L[exportDoc.Id] = exportDoc;
var exportReports = new SupReportService(service, new FakeKpi { L = new() { exportDoc } }, dueCalendar, depts);
async Task<string> VisibleDue(AppUser viewer, params Guid[] ids)
{
    var due = await exportReports.GetVisibleDueInfosAsync(ids, viewer.Id);
    return string.Join(",", new[] { exportOwed, exportBorrowed }.Where(x => due.ContainsKey(x.Id)).Select(x => $"{x.ItemName} {due[x.Id].DueDate:dd/MM}"));
}
Check("Xuất danh sách: PQLN thấy hạn cả hai chiều nợ", "PKH nợ 10/11,PQLN nợ 06/11", await VisibleDue(ql, exportDoc.Id));
Check("Xuất danh sách: PDV không thấy chứng từ PKH nợ PQLN", "PQLN nợ 06/11", await VisibleDue(dv, exportDoc.Id));
Check("Xuất danh sách: PKH chỉ thấy chứng từ của mình", "PKH nợ 10/11", await VisibleDue(nv, exportDoc.Id));
Check("Xuất danh sách: không trả hồ sơ ngoài danh sách yêu cầu", "", await VisibleDue(ql, Guid.NewGuid()));
var exportItem = (await service.GetAllAsync(null, null, null, dv.Id)).First(x => x.Id == exportDoc.Id).DebtItemPreviews.Single();
Check("Danh sách ghi đúng phòng nợ và phòng nhận", "PQLN nợ: PQLN>PDV", $"{exportItem.Name}: {exportItem.SourceCode}>{exportItem.TargetCode}");

// ---------- Luồng PKH → PDV: PDV chọn lưu tại phòng hoặc chuyển PKT ----------
var kt = users.Add("nvPKT", "staff", depts.L.Find(d => d.Code == "PKT"));
var dv2 = users.Add("nvPDV2", "staff", pdv);
var supDv = users.Add("supPDV", "manager", pdv);
var supKt = users.Add("supPKT", "manager", depts.L.Find(d => d.Code == "PKT"));
var kt2 = users.Add("nvPKT2", "staff", depts.L.Find(d => d.Code == "PKT"));
async Task<string> Blocked(Func<Task> action)
{
    try { await action(); return "OK"; }
    catch (Exception x) when (x is InvalidOperationException or UnauthorizedAccessException) { return "chặn"; }
}
string St(Guid id) => docs.L[id].Status.ToString();
async Task<bool> Sees(AppUser who, Guid id) => (await service.GetAllAsync(null, null, null, who.Id)).Any(x => x.Id == id);
async Task<bool> InPdvReport(Guid id) => System.Text.Json.JsonSerializer.Serialize(await exportReports.GetPdvSupReportAsync(supDv.Id)).Contains(docs.L[id].DocumentNumber);
async Task<Guid> DirectFull(bool supplyFirst = false)
{
    var id = await Create(Direct);
    await service.PkhSupApproveAsync(id, null, sup.Id);
    await service.PdvTakeOwnershipAsync(id, dv.Id);
    if (supplyFirst) { await Supplement(id, nv.Id, "A"); await Verify(id, dv.Id, "A"); }
    await service.PdvPostEntryAsync(id, null, dv.Id);
    if (!supplyFirst) { await Supplement(id, nv.Id, "A"); await Verify(id, dv.Id, "A"); }
    return id;
}
var s1 = await DirectFull();
Check("PKH-PDV: đủ chứng từ -> chờ PDV chọn, không tự hoàn tất", "PdvPendingTransferPkt", St(s1));
Check("PKH-PDV: đủ chứng từ trước bút toán cũng chờ chọn", "PdvPendingTransferPkt", St(await DirectFull(true)));
Check("Người khác không chọn thay được", "chặn,chặn,chặn,chặn", string.Join(",",
    await Blocked(() => service.PdvStoreAtPdvAsync(s1, null, dv2.Id)), await Blocked(() => service.PdvTransferToPktAsync(s1, null, dv2.Id)),
    await Blocked(() => service.PdvStoreAtPdvAsync(s1, null, supDv.Id)), await Blocked(() => service.PdvStoreAtPdvAsync(s1, null, nv.Id))));
await service.PdvStoreAtPdvAsync(s1, null, dv.Id);
Check("Lưu tại PDV -> hoàn tất", "Completed", St(s1));
Check("Đã lưu tại PDV -> không đổi lại được", "chặn,chặn", await Blocked(() => service.PdvTransferToPktAsync(s1, null, dv.Id)) + "," + await Blocked(() => service.PdvStoreAtPdvAsync(s1, null, dv.Id)));

var s2 = await DirectFull();
var seen = new List<string>();
async Task Look() => seen.Add($"{St(s2)}:{await Sees(supDv, s2)}/{await InPdvReport(s2)}");
await Look();
await service.PdvTransferToPktAsync(s2, null, dv.Id); await Look();
await service.PktTakeOwnershipAsync(s2, kt.Id); await Look();
await service.ReassignReceiverAsync(s2, kt2.Id, "PKT", "đổi người", supKt.Id);
await service.PktRejectReceiveAsync(s2, "không thuộc PKT", kt2.Id); await Look();
Check("SUP PDV thấy hồ sơ ở mọi bước PKT (danh sách/báo cáo)",
    "PdvPendingTransferPkt:True/True PktPendingReceive:True/True PktReceived:True/True PktRejected:True/True", string.Join(" ", seen));
await service.PdvTransferToPktAsync(s2, null, dv.Id);
await service.PktTakeOwnershipAsync(s2, kt.Id);
await service.PktConfirmReceiveAsync(s2, null, kt.Id);
Check("PKT từ chối -> PDV chuyển lại -> PKT xác nhận", "Completed", St(s2));
var s3 = await DirectFull();
await service.PdvTransferToPktAsync(s3, null, dv.Id);
await service.PktTakeOwnershipAsync(s3, kt.Id);
await service.PktRejectReceiveAsync(s3, "không thuộc PKT", kt.Id);
Check("PKT từ chối -> PDV lưu tại phòng", "OK Completed", await Blocked(() => service.PdvStoreAtPdvAsync(s3, null, dv.Id)) + " " + St(s3));

docs.L[std].Status = DocumentStatus.PktPendingReceive;
docs.L[std].CurrentDepartmentId = depts.L.Find(d => d.Code == "PKT").Id;
Check("Luồng tiêu chuẩn: SUP PDV cũng thấy khi ở PKT", "True/True", $"{await Sees(supDv, std)}/{await InPdvReport(std)}");
docs.L[std].Status = DocumentStatus.PktRejected;
Check("Luồng tiêu chuẩn: không được lưu tại PDV", "chặn", await Blocked(() => service.PdvStoreAtPdvAsync(std, null, dv.Id)));
var pq = await Create(PkhPqln);
await service.PkhSupApproveAsync(pq, null, sup.Id);
await service.PqlnTakeOwnershipAsync(pq, ql.Id);
await service.PqlnSubmitSupAsync(pq, null, ql.Id);
await Supplement(pq, nv.Id, "A"); await Verify(pq, ql.Id, "A");
Check("PKH-PQLN: vẫn tự hoàn tất khi đủ chứng từ", "Completed", St(pq));

// ---------- Luồng nội bộ PGD tại quầy + vai trò Cán bộ tác nghiệp ----------
const string Pgd = "pgd_noi_bo", Counter = "pgd_counter";
var cd = depts.Add("PGD_CD");
var llq = depts.Add("PGD_LLQ");
var pA = users.Add("A", "staff", cd);
var pB = users.Add("B", "staff", cd);
var pSup = users.Add("supCD", "manager", cd);
var lA = users.Add("A2", "staff", llq);
var lC = users.Add("C2", Counter, llq);
var lSup = users.Add("supLLQ", "manager", llq);
var supQl = users.Add("supPQLN", "manager", pqln);
async Task<Guid> CreateBy(AppUser who, string wf, params string[] names) => (await service.CreateAsync(new CreateDebtDocumentRequest
{
    CustomerName = "KH", CustomerType = "company", WorkflowType = wf, HasDebtDocuments = names.Length > 0,
    DebtItems = names.Select(n => new CreateDebtItemRequest { ItemName = n, Quantity = 1 }).ToList()
}, who.Id)).Id;
async Task<string> All(params Func<Task>[] actions)
{
    var r = new List<string>();
    foreach (var a in actions) r.Add(await Blocked(a));
    return string.Join(",", r);
}

Check("PGD chưa có cán bộ tác nghiệp -> không tạo được hồ sơ nội bộ", "chặn", await Blocked(() => CreateBy(pA, Pgd, "x")));
var pC = users.Add("C", Counter, cd);
var pD = users.Add("D", Counter, cd);
Check("KHDN, PQLN, PDV, tác nghiệp, SUP không tạo được hồ sơ nội bộ", "chặn,chặn,chặn,chặn,chặn", await All(
    () => CreateBy(nv, Pgd, "x"), () => CreateBy(ql, Pgd, "x"), () => CreateBy(dv, Pgd, "x"), () => CreateBy(pC, Pgd, "x"), () => CreateBy(pSup, Pgd, "x")));
Check("Tác nghiệp cũng không tạo được 3 luồng cũ; A vẫn tạo được", "chặn,chặn,chặn,OK,OK,OK", await All(
    () => CreateBy(pC, Standard, "x"), () => CreateBy(pC, Direct, "x"), () => CreateBy(pC, PkhPqln, "x"),
    () => CreateBy(pA, Standard, "x"), () => CreateBy(pA, Direct, "x"), () => CreateBy(pA, PkhPqln, "x")));

var g1 = await CreateBy(pA, Pgd, "x", "y");
Check("Chưa duyệt: tác nghiệp chưa thấy, không nhận được", "False chặn", $"{await Sees(pC, g1)} {await Blocked(() => service.PdvTakeOwnershipAsync(g1, pC.Id))}");
Check("Chỉ SUP đúng PGD duyệt được", "chặn,chặn,chặn,OK", await All(
    () => service.PkhSupApproveAsync(g1, null, lSup.Id), () => service.PkhSupApproveAsync(g1, null, sup.Id),
    () => service.PkhSupApproveAsync(g1, null, pC.Id), () => service.PkhSupApproveAsync(g1, null, pSup.Id)));
Check("Duyệt xong ở lại PGD, chờ tác nghiệp", "PdvPendingReceive PGD_CD", $"{St(g1)} {depts.L.Find(x => x.Id == docs.L[g1].CurrentDepartmentId).Code}");
Check("A, B, SUP, PDV, tác nghiệp PGD khác đều không nhận được", "chặn,chặn,chặn,chặn,chặn", await All(
    () => service.PdvTakeOwnershipAsync(g1, pA.Id), () => service.PdvTakeOwnershipAsync(g1, pB.Id), () => service.PdvTakeOwnershipAsync(g1, pSup.Id),
    () => service.PdvTakeOwnershipAsync(g1, dv.Id), () => service.PdvTakeOwnershipAsync(g1, lC.Id)));
async Task<string> Viewers(Guid id)
{
    var r = new List<string>();
    foreach (var u in new[] { pA, pB, pC, pD, pSup, lA, lC, lSup, dv, supDv, ql, supQl, nv, sup, kt, supKt })
        if (await Sees(u, id)) r.Add(u.Name);
    return string.Join(",", r);
}
Check("Chờ nhận: chỉ A, C, D, SUP PGD thấy (PKT vốn xem được mọi hồ sơ)", "A,C,D,supCD,nvPKT,supPKT", await Viewers(g1));
await service.PdvTakeOwnershipAsync(g1, pC.Id);
Check("C nhận rồi: D không còn thấy", "A,C,supCD,nvPKT,supPKT", await Viewers(g1));
Check("Mở trực tiếp hồ sơ: SUP PDV, B, PGD khác bị chặn", "chặn,chặn,chặn", await All(
    () => service.GetByIdAsync(g1, supDv.Id), () => service.GetByIdAsync(g1, pB.Id), () => service.GetByIdAsync(g1, lSup.Id)));
Check("Chỉ C đi được bút toán", "chặn,chặn,chặn,OK", await All(
    () => service.PdvPostEntryAsync(g1, null, pD.Id), () => service.PdvPostEntryAsync(g1, null, pA.Id),
    () => service.PdvPostEntryAsync(g1, null, dv.Id), () => service.PdvPostEntryAsync(g1, null, pC.Id)));
Check("B và C không bổ sung thay A", "chặn,chặn", await All(() => Supplement(g1, pB.Id, "x"), () => Supplement(g1, pC.Id, "x")));
await Supplement(g1, pA.Id, "x", "y");
Check("A bổ sung: chứng từ vẫn phải chờ C xác nhận", "0 PdvEntryApproved", $"{docs.L[g1].DebtItems.Count(i => i.IsVerifiedByPdv)} {St(g1)}");
Check("A, B, D, SUP không xác nhận được", "chặn,chặn,chặn,chặn", await All(
    () => Verify(g1, pA.Id, "x"), () => Verify(g1, pB.Id, "x"), () => Verify(g1, pD.Id, "x"), () => Verify(g1, pSup.Id, "x")));
Check("C từ chối 1 chứng từ, A bổ sung lại", "OK,OK,OK", await All(
    () => service.RejectSupplementItemAsync(g1, ItemId(g1, "y"), new RejectSupplementItemRequest("mờ"), pC.Id),
    () => Verify(g1, pC.Id, "x"), () => Supplement(g1, pA.Id, "y")));
Check("Đổi người nhận: chỉ sang tác nghiệp cùng PGD, chỉ SUP PGD", "chặn,chặn,chặn,chặn,OK", await All(
    () => service.ReassignReceiverAsync(g1, pB.Id, "PDV", "nghỉ", pSup.Id), () => service.ReassignReceiverAsync(g1, lC.Id, "PDV", "nghỉ", pSup.Id),
    () => service.ReassignReceiverAsync(g1, pD.Id, "PDV", "nghỉ", supDv.Id), () => service.ReassignReceiverAsync(g1, pD.Id, "PDV", "nghỉ", lSup.Id),
    () => service.ReassignReceiverAsync(g1, pD.Id, "PDV", "nghỉ", pSup.Id)));
Check("Sau khi đổi: C hết quyền, D xác nhận -> chờ chọn nơi lưu", "chặn,OK PdvPendingTransferPkt",
    await All(() => Verify(g1, pC.Id, "y"), () => Verify(g1, pD.Id, "y")) + " " + St(g1));
Check("Chỉ D chọn nơi lưu", "chặn,chặn,chặn,OK", await All(
    () => service.PdvStoreAtPdvAsync(g1, null, pC.Id), () => service.PdvStoreAtPdvAsync(g1, null, pSup.Id),
    () => service.PdvStoreAtPdvAsync(g1, null, dv.Id), () => service.PdvStoreAtPdvAsync(g1, null, pD.Id)));
Check("Lưu tại PGD -> hoàn tất, không mở lại", "Completed chặn", $"{St(g1)} {await Blocked(() => service.PdvTransferToPktAsync(g1, null, pD.Id))}");
Check("Lịch sử không nhắc tới PDV", "0", $"{docs.L[g1].History.Count(h => (h.Notes ?? "").Contains("PDV"))}");

var g2 = await CreateBy(pA, Pgd, "x");
await service.PkhSupApproveAsync(g2, null, pSup.Id);
await service.PdvTakeOwnershipAsync(g2, pC.Id);
await service.PdvPostEntryAsync(g2, null, pC.Id);
await Supplement(g2, pA.Id, "x"); await Verify(g2, pC.Id, "x");
await service.PdvTransferToPktAsync(g2, null, pC.Id);
Check("Ở PKT: PKT và PGD thấy, PDV/PQLN không", "A,C,supCD,nvPKT,supPKT", string.Join(",", (await Viewers(g2)).Split(',')));
await service.PktTakeOwnershipAsync(g2, kt.Id);
await service.PktRejectReceiveAsync(g2, "thiếu", kt.Id);
Check("PKT từ chối -> về đúng PGD", "PktRejected PGD_CD", $"{St(g2)} {depts.L.Find(x => x.Id == docs.L[g2].CurrentDepartmentId).Code}");
Check("PDV không chọn thay; C chọn lưu tại PGD", "chặn,OK Completed", await All(
    () => service.PdvStoreAtPdvAsync(g2, null, dv.Id), () => service.PdvStoreAtPdvAsync(g2, null, pC.Id)) + " " + St(g2));

var g3 = await CreateBy(pA, Pgd, "x");
await service.PkhSupApproveAsync(g3, null, pSup.Id);
await service.PdvTakeOwnershipAsync(g3, pC.Id);
await service.ReturnByCodeAsync(g3, "PGD_CD", "sai CIF", pC.Id);
Check("C trả hồ sơ về cho A, A gửi lại SUP", "ReturnedToPkh OK PkhPendingSup", $"{St(g3)} {await Blocked(() => service.ResubmitPkhAsync(g3, null, pA.Id))} {St(g3)}");
pA.Department = khdn; pA.DepartmentId = khdn.Id;
Check("A chuyển phòng: hồ sơ vẫn của PGD, SUP cũ duyệt được, SUP mới không", "chặn,OK PGD_CD", await All(
    () => service.PkhSupApproveAsync(g3, null, sup.Id), () => service.PkhSupApproveAsync(g3, null, pSup.Id)) + " " + (await service.GetByIdAsync(g3, pSup.Id)).OriginDepartmentCode);
pA.Department = cd; pA.DepartmentId = cd.Id;

async Task<string> CounterReport(AppUser who, string code)
    => string.Join(",", (await exportReports.GetPgdCounterSupReportAsync(who.Id, code)).Documents.Select(x => x.DocumentId == g1 ? "g1" : x.DocumentId == g2 ? "g2" : x.DocumentId == g3 ? "g3" : "?").Order());
Check("Báo cáo Tác nghiệp: SUP CD thấy, SUP LLQ và Admin xem LLQ trống", "g1,g2,g3||", $"{await CounterReport(pSup, "PGD_CD")}|{await CounterReport(lSup, "PGD_LLQ")}|{await CounterReport(admin, "PGD_LLQ")}");
Check("Báo cáo SUP PDV không có hồ sơ nội bộ", "False/False", $"{await InPdvReport(g1)}/{await InPdvReport(g2)}");

// KPI: A bổ sung trễ 13/11 (hạn 10/11 hoặc 13/11 theo cấu hình PKH-PDV), tác nghiệp chọn trễ -> đều tính cho PGD
async Task<string> PgdKpi(DateTime supplemented, DateTime? stored, DateTime? transfer = null)
{
    var doc = new DebtDocument
    {
        DocumentNumber = "NB", CustomerName = "KH", WorkflowType = Pgd, IssueDate = new(2026, 11, 2), EntryPostedAt = Day(2),
        CreatedByUser = pA, CreatedByUserId = pA.Id, PdvReceiver = pC, PdvReceiverId = pC.Id, CurrentDepartment = cd, CurrentDepartmentId = cd.Id,
        Status = stored != null ? DocumentStatus.Completed : transfer != null ? DocumentStatus.PktPendingReceive : DocumentStatus.PdvPendingTransferPkt, PktTransferredAt = transfer
    };
    var it = Item("a", cd, cd, supplemented);
    it.IsVerifiedByPdv = true;
    doc.DebtItems.Add(it);
    doc.History.Add(new() { Action = DebtManagement.Domain.Entities.CirculationAction.Completed, StatusAfter = DocumentStatus.PdvPendingTransferPkt, CreatedAt = supplemented });
    if (stored != null) doc.History.Add(new() { Action = CirculationAction.Completed, StatusAfter = DocumentStatus.Completed, CreatedAt = stored.Value });
    var repo = new FakeKpi { L = new() { doc } };
    var p = await new KpiCalculationService(repo, new WorkingCalendarService(repo, users), users, depts, settings).CalculateOrRefreshPeriodAsync(2026, 11, admin.Id);
    return string.Join(" | ", p.Violations.OrderBy(v => v.DebtItemId == null).Select(v => $"{v.FinalDepartmentCode} trễ {v.DelayWorkingDays} {v.ItemName}"));
}
Check("KPI nội bộ: đúng hạn cả hai -> không trừ", "", await PgdKpi(Day(9), Day(12)));
Check("KPI nội bộ: A trễ và C trễ đều tính cho PGD, tách hai lỗi",
    "PGD_CD trễ 3 a (Nợ Tác nghiệp) | PGD_CD trễ 1 Tác nghiệp: Chậm xác nhận / chọn nơi lưu hồ sơ", await PgdKpi(Day(18), Day(24)));
Check("KPI nội bộ: chuyển PKT trễ", "PGD_CD trễ 1 Tác nghiệp: Chậm bàn giao hồ sơ sang PKT", await PgdKpi(Day(9), null, Day(13)));

var userService = new UserService(users, depts, docs);
Check("Vai trò tác nghiệp chỉ gán được ở PGD", "chặn,chặn,OK", await All(
    () => userService.UpdateAsync(dv2.Id, new UpdateUserRequest(dv2.Name, pdv.Id, Counter, true, null)),
    () => userService.CreateAsync(new CreateUserRequest("E", "e@x", "", khdn.Id, Counter)),
    () => userService.CreateAsync(new CreateUserRequest("E", "e@x", "", cd.Id, Counter))));
var g4 = await CreateBy(pB, Pgd, "x");
Check("Cảnh báo khi đổi vai trò mà còn hồ sơ tự tạo", "True", $"{(await userService.GetChangeWarningAsync(pB.Id, new UpdateUserRequest("B", cd.Id, Counter, true, null)))?.Contains(docs.L[g4].DocumentNumber)}");
Check("Không cảnh báo khi không đổi vai trò", "True", $"{await userService.GetChangeWarningAsync(pB.Id, new UpdateUserRequest("B", cd.Id, "staff", true, null)) == null}");

// ---------- Hồ sơ tiến độ: chỉ nhân viên PQLN tạo, PQLN / PKH / PGD xem toàn bộ ----------
var progressRepo = new FakeProgress();
var progress = new ProgressRecordService(progressRepo, docs, service, depts, users);
var qlSup = users.Add("supPQLN", "manager", pqln);
var ktUser = users.Add("nvPKT", "staff", depts.L.Find(d => d.Code == "PKT"));
var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
ProgressRecordLine PLine(string name, int months, DateOnly? start = null) => new() { RecordName = name, TermMonths = months, StartDate = start ?? today };
CreateProgressRecordsRequest NewProgress(params ProgressRecordLine[] lines) => new() { CustomerCif = " 123 ", CustomerName = " Công ty A ", Lines = lines.ToList() };
async Task<string> Outcome(Func<Task> action)
{
    try { await action(); return "OK"; }
    catch (UnauthorizedAccessException) { return "không có quyền"; }
    catch (InvalidOperationException e) { return e.Message; }
}
async Task<string> Outcomes(IEnumerable<AppUser> who, Func<AppUser, Task> action)
{
    var results = new List<string>();
    foreach (var w in who) results.Add($"{w.Name}:{(await Outcome(() => action(w)) == "OK" ? "được" : "chặn")}");
    return string.Join(" ", results);
}

Check("Tiến độ: ai được tạo", "nvPQLN:được supPQLN:chặn nvKHDN:chặn supKHDN:chặn nvPDV:chặn nvPKT:chặn admin:chặn",
    await Outcomes([ql, qlSup, nv, sup, dv, ktUser, admin], w => progress.CreateAsync(NewProgress(PLine("TD1", 3)), w.Id)));
Check("Tiến độ: ai được xem", $"nvPQLN:được supPQLN:được nvKHDN:được supKHDN:được {pA.Name}:được admin:được nvPDV:chặn nvPKT:chặn {pC.Name}:chặn",
    await Outcomes([ql, qlSup, nv, sup, pA, admin, dv, ktUser, pC], w => progress.GetAllAsync(w.Id)));
Check("Tiến độ: PKH xem được toàn bộ, đã bỏ khoảng trắng thừa", "123|Công ty A|TD1",
    string.Join(";", (await progress.GetAllAsync(nv.Id)).Select(x => $"{x.CustomerCif}|{x.CustomerName}|{x.RecordName}")));
Check("Tiến độ: tác nghiệp PGD, PDV không có số nhắc và không lỗi", "0,0",
    $"{await progress.CountNeedingAttentionAsync(pC.Id)},{await progress.CountNeedingAttentionAsync(dv.Id)}");

progressRepo.L.Clear();
await progress.CreateAsync(NewProgress(PLine("cuối tháng", 1, new(2027, 1, 31)), PLine("nhuận", 1, new(2028, 1, 31)), PLine("36", 36, new(2027, 1, 15))), ql.Id);
Check("Tiến độ: hạn theo ngày lịch", "28/02/2027,29/02/2028,15/01/2030", string.Join(",", progressRepo.L.Select(x => $"{x.DueDate:dd/MM/yyyy}")));
Check("Tiến độ: thiếu tên / thời hạn / CIF / ngày sai -> không tạo dòng nào",
    "Vui lòng nhập Tên hồ sơ tiến độ.|Vui lòng chọn thời hạn cho \"b\".|Vui lòng nhập Mã CIF.|Ngày bắt đầu của \"c\" không hợp lệ.|Vui lòng nhập ít nhất 1 hồ sơ tiến độ.|3",
    string.Join("|",
        await Outcome(() => progress.CreateAsync(NewProgress(PLine("a", 1), PLine(" ", 1)), ql.Id)),
        await Outcome(() => progress.CreateAsync(NewProgress(PLine("b", 0)), ql.Id)),
        await Outcome(() => progress.CreateAsync(new CreateProgressRecordsRequest { CustomerName = "A", Lines = [PLine("a", 1)] }, ql.Id)),
        await Outcome(() => progress.CreateAsync(NewProgress(PLine("c", 1, default(DateOnly))), ql.Id)),
        await Outcome(() => progress.CreateAsync(NewProgress(), ql.Id)),
        progressRepo.L.Count));

progressRepo.L.Clear();
await progress.CreateAsync(NewProgress(
    PLine("quá hạn", 1, today.AddMonths(-1).AddDays(-5)), PLine("còn lâu", 12), PLine("sắp", 1, today.AddDays(-10))), ql.Id);
Check("Tiến độ: tình trạng và thứ tự theo hạn", "quá hạn:overdue sắp:due_soon còn lâu:on_track",
    string.Join(" ", (await progress.GetAllAsync(ql.Id)).Select(x => $"{x.RecordName}:{x.State}")));
Check("Tiến độ: số nhắc gồm sắp đến hạn và quá hạn", "2", $"{await progress.CountNeedingAttentionAsync(nv.Id)}");
Check("Tiến độ: mốc sắp đến hạn đúng 30 ngày, đến hạn hôm nay chưa là quá hạn", "due_soon,on_track,due_soon,overdue",
    string.Join(",", new[] { 30, 31, 0, -1 }.Select(n => DebtManagement.Shared.Constants.ProgressConstants.StateOf("active", today.AddDays(n), today))));

var rec = progressRepo.L.First(x => x.RecordName == "còn lâu");
UpdateProgressRecordRequest PEdit(int months, string reason, string notes = null, DateTime? seen = null) => new()
{
    CustomerCif = "123", CustomerName = "Công ty A", RecordName = "còn lâu", StartDate = rec.StartDate,
    TermMonths = months, Reason = reason, Notes = notes, ExpectedUpdatedAt = seen ?? rec.UpdatedAt
};
var opened = rec.UpdatedAt;
Check("Tiến độ: đổi hạn phải có lý do, sửa ghi chú thì không", "Vui lòng nhập lý do thay đổi hạn.|OK",
    await Outcome(() => progress.UpdateAsync(rec.Id, PEdit(18, " "), ql.Id)) + "|" + await Outcome(() => progress.UpdateAsync(rec.Id, PEdit(12, null, "n"), ql.Id)));
Check("Tiến độ: màn hình cũ không ghi đè bản mới", "True",
    $"{(await Outcome(() => progress.UpdateAsync(rec.Id, PEdit(18, "x", seen: opened.AddSeconds(-1)), ql.Id))).Contains("vừa được người khác cập nhật")}");
await progress.UpdateAsync(rec.Id, PEdit(18, "KH xin thêm", "n"), ql.Id);
Check("Tiến độ: gia hạn ghi lại hạn cũ và lý do", $"Gia hạn|{today.AddMonths(12):dd/MM/yyyy}|KH xin thêm|{today.AddMonths(18):dd/MM/yyyy}",
    $"{rec.Logs.Last().Action}|{rec.Logs.Last().Detail.Split('\'')[1]}|{rec.Logs.Last().Detail.Split("Lý do: ")[1]}|{rec.DueDate:dd/MM/yyyy}");
Check("Tiến độ: hủy phải có lý do; đã đóng thì không sửa được", "Vui lòng nhập lý do hủy.|OK|chặn|chặn",
    await Outcome(() => progress.CancelAsync(rec.Id, "", ql.Id)) + "|" + await Outcome(() => progress.CompleteAsync(rec.Id, null, ql.Id))
    + "|" + (await Outcome(() => progress.CancelAsync(rec.Id, "x", ql.Id)) == "OK" ? "được" : "chặn")
    + "|" + (await Outcome(() => progress.UpdateAsync(rec.Id, PEdit(1, "x"), ql.Id)) == "OK" ? "được" : "chặn"));
Check("Tiến độ: PKH không gia hạn / hoàn tất / hủy được", "không có quyền", await Outcome(() => progress.CompleteAsync(progressRepo.L[0].Id, null, nv.Id)));

// Tạo kèm khi PQLN hoàn tất xử lý hồ sơ nợ
async Task<Guid> PAtPqln(string wf, string cif)
{
    var id = (await service.CreateAsync(new CreateDebtDocumentRequest { CustomerName = "KH gốc", CustomerCif = cif, WorkflowType = wf }, nv.Id)).Id;
    await service.PkhSupApproveAsync(id, null, sup.Id);
    await service.PqlnTakeOwnershipAsync(id, ql.Id);
    return id;
}
progressRepo.L.Clear();
var withProgress = await PAtPqln(Standard, "999");
await progress.SubmitPqlnWithProgressAsync(withProgress, null, NewProgress(PLine("TD", 6), PLine("TD2", 1)), ql.Id);
Check("Tiến độ kèm hồ sơ chuẩn: hồ sơ sang PDV, KH lấy theo hồ sơ nợ",
    $"PdvPendingReceive 999|KH gốc|TD|KHDN|{docs.L[withProgress].DocumentNumber} 999|KH gốc|TD2|KHDN|{docs.L[withProgress].DocumentNumber}",
    $"{docs.L[withProgress].Status} {string.Join(" ", progressRepo.L.Select(x => $"{x.CustomerCif}|{x.CustomerName}|{x.RecordName}|{x.SourceDepartmentCode}|{x.SourceDocumentNumber}"))}");
Check("Tiến độ: chuyển lần nữa khi hồ sơ không còn ở PQLN -> không tạo thêm", "chặn 2",
    $"{(await Outcome(() => progress.SubmitPqlnWithProgressAsync(withProgress, null, NewProgress(PLine("TD", 6)), ql.Id)) == "OK" ? "được" : "chặn")} {progressRepo.L.Count}");
var noCif = await PAtPqln(PkhPqln, null);
Check("Tiến độ: hồ sơ nợ chưa có CIF và không nhập -> không chuyển", "Vui lòng nhập Mã CIF. PqlnReceived",
    $"{await Outcome(() => progress.SubmitPqlnWithProgressAsync(noCif, null, new CreateProgressRecordsRequest { Lines = [PLine("TD", 6)] }, ql.Id))} {docs.L[noCif].Status}");
Check("Tiến độ kèm luồng PKH-PQLN", "OK Completed 3",
    $"{await Outcome(() => progress.SubmitPqlnWithProgressAsync(noCif, null, new CreateProgressRecordsRequest { CustomerCif = "555", Lines = [PLine("TD", 6)] }, ql.Id))} {docs.L[noCif].Status} {progressRepo.L.Count}");

// ---------- Cài đặt "Chuyển hồ sơ sang PKT": tắt thì tự hoàn tất, bật lại không tính ngược ----------
var settingRepo = new FakeSettingRepo();
var realSettings = new SystemSettingService(settingRepo, users);
Check("Cài đặt PKT: chưa lưu gì -> mặc định tắt", "False", $"{await realSettings.IsPktTransferEnabledAsync()}");
Check("Cài đặt PKT: chỉ Admin đổi được", "chặn,chặn,OK", await All(
    () => realSettings.SetPktTransferEnabledAsync(true, supDv.Id), () => realSettings.SetPktTransferEnabledAsync(true, kt.Id),
    () => realSettings.SetPktTransferEnabledAsync(true, admin.Id)));
var firstOn = (await realSettings.GetPktTransferSettingAsync()).EnabledSince;
await realSettings.SetPktTransferEnabledAsync(true, admin.Id);
Check("Cài đặt PKT: lưu lại không đổi ngày bật", "True True", $"{firstOn.HasValue} {firstOn == (await realSettings.GetPktTransferSettingAsync()).EnabledSince}");
await realSettings.SetPktTransferEnabledAsync(false, admin.Id);
Check("Cài đặt PKT: tắt -> không còn ngày bật, vẫn ghi người đổi", "False  admin",
    $"{(await realSettings.GetPktTransferSettingAsync()) is var off && off.Enabled} {off.EnabledSince} {off.UpdatedByUserName}");

async Task<Guid> StandardFull(bool pqlnOwes, bool payBeforeEntry = false)
{
    var id = await Create(Standard);
    await service.PkhSupApproveAsync(id, null, sup.Id);
    await service.PqlnTakeOwnershipAsync(id, ql.Id);
    if (pqlnOwes) await service.AddDebtItemsAsync(id, new AddDebtItemsRequest(new() { new() { ItemName = "TB" } }, null), ql.Id);
    await service.PqlnSubmitSupAsync(id, null, ql.Id);
    await service.PdvTakeOwnershipAsync(id, dv.Id);
    if (!payBeforeEntry) await service.PdvPostEntryAsync(id, null, dv.Id);
    await Supplement(id, nv.Id, "A"); await Verify(id, ql.Id, "A");
    if (pqlnOwes)
    {
        Check($"Tiêu chuẩn: PQLN còn nợ PDV -> chưa hoàn tất ({(settings.PktSince != null ? "bật" : "tắt")})", payBeforeEntry ? "PdvReceived" : "PdvEntryApproved", St(id));
        await Supplement(id, ql.Id, "TB"); await Verify(id, dv.Id, "TB");
    }
    if (payBeforeEntry) await service.PdvPostEntryAsync(id, null, dv.Id);
    return id;
}
async Task<Guid> PgdFull()
{
    var id = await CreateBy(pA, Pgd, "x");
    await service.PkhSupApproveAsync(id, null, pSup.Id);
    await service.PdvTakeOwnershipAsync(id, pC.Id);
    await service.PdvPostEntryAsync(id, null, pC.Id);
    await Supplement(id, pA.Id, "x"); await Verify(id, pC.Id, "x");
    return id;
}

Check("BẬT: tiêu chuẩn chờ chuyển PKT", "PdvPendingTransferPkt PdvPendingTransferPkt", $"{St(await StandardFull(true))} {St(await StandardFull(true, true))}");

// Hồ sơ dở ở từng bước PKT lúc tắt
Guid w1 = await StandardFull(true), w2 = await StandardFull(true), w3 = await StandardFull(true), w4 = await DirectFull(), w5 = await PgdFull();
await service.PdvTransferToPktAsync(w2, null, dv.Id);
await service.PdvTransferToPktAsync(w3, null, dv.Id);
await service.PktTakeOwnershipAsync(w3, kt.Id);
var doneOn = await DirectFull();
await service.PdvStoreAtPdvAsync(doneOn, null, dv.Id);

settings.PktSince = null;
Check("TẮT: tiêu chuẩn tự hoàn tất khi PDV xác nhận chứng từ cuối", "Completed", St(await StandardFull(true)));
var pqlnLast = await StandardFull(false);
Check("TẮT: PQLN không nợ PDV -> PQLN xác nhận cuối là hoàn tất", "Completed True", $"{St(pqlnLast)} {docs.L[pqlnLast].CompletedByUserId == ql.Id}");
Check("TẮT: đủ chứng từ trước bút toán -> đi bút toán là hoàn tất", "Completed Completed", $"{St(await StandardFull(true, true))} {St(await DirectFull(true))}");
var offDirect = await DirectFull();
Check("TẮT: PKH-PDV tự hoàn tất, không qua bước PKT", "Completed False True", $"{St(offDirect)} {docs.L[offDirect].PdvFinalVerifierId.HasValue} {docs.L[offDirect].CompletedAt.HasValue}");
var offPgd = await PgdFull();
Check("TẮT: nội bộ PGD tự hoàn tất, lịch sử không nhắc PDV/PKT", "Completed 0", $"{St(offPgd)} {docs.L[offPgd].History.Count(h => (h.Notes ?? "").Contains("PDV") || (h.Notes ?? "").Contains("PKT"))}");
Check("TẮT: hồ sơ đã hoàn tất không thao tác được nữa", "chặn,chặn", await All(
    () => service.PdvStoreAtPdvAsync(offDirect, null, dv.Id), () => service.PdvTransferToPktAsync(offDirect, null, dv.Id)));
Check("TẮT: chặn chuyển PKT ở cả ba luồng", "chặn,chặn,chặn", await All(
    () => service.PdvTransferToPktAsync(w1, null, dv.Id), () => service.PdvTransferToPktAsync(w4, null, dv.Id), () => service.PdvTransferToPktAsync(w5, null, pC.Id)));
Check("TẮT: hồ sơ dở vẫn lưu tại phòng được, đúng người giữ", "chặn,OK,OK,OK CompletedCompletedCompleted", await All(
    () => service.PdvStoreAtPdvAsync(w1, null, dv2.Id), () => service.PdvStoreAtPdvAsync(w1, null, dv.Id),
    () => service.PdvStoreAtPdvAsync(w4, null, dv.Id), () => service.PdvStoreAtPdvAsync(w5, null, pC.Id)) + $" {St(w1)}{St(w4)}{St(w5)}");
Check("TẮT: PKT xử lý nốt hồ sơ đang giữ", "OK,OK,OK Completed", await All(
    () => service.PktTakeOwnershipAsync(w2, kt.Id), () => service.PktConfirmReceiveAsync(w2, null, kt.Id),
    () => service.PktRejectReceiveAsync(w3, "thiếu", kt.Id)) + $" {St(w2)}");
Check("TẮT: PKT từ chối -> PDV không chuyển lại, chỉ lưu tại PDV", "chặn,OK Completed", await All(
    () => service.PdvTransferToPktAsync(w3, null, dv.Id), () => service.PdvStoreAtPdvAsync(w3, null, dv.Id)) + $" {St(w3)}");
var pqOff = await Create(PkhPqln);
await service.PkhSupApproveAsync(pqOff, null, sup.Id);
await service.PqlnTakeOwnershipAsync(pqOff, ql.Id);
await service.PqlnSubmitSupAsync(pqOff, null, ql.Id);
await Supplement(pqOff, nv.Id, "A"); await Verify(pqOff, ql.Id, "A");
Check("TẮT: PKH-PQLN không đổi, vẫn không lưu tại PDV được", "Completed chặn", $"{St(pqOff)} {await Blocked(() => service.PdvStoreAtPdvAsync(pqOff, null, dv.Id))}");
Check("TẮT: danh sách và chi tiết báo đang tắt", "False False",
    $"{(await service.GetAllAsync(null, null, null, dv.Id)).Any(x => x.PktTransferEnabled)} {(await service.GetByIdAsync(offDirect, dv.Id)).PktTransferEnabled}");

// Hồ sơ còn nợ lúc tắt, bật lại trước khi xác nhận chứng từ cuối -> theo cài đặt lúc xác nhận
var across = await Create(Direct);
await service.PkhSupApproveAsync(across, null, sup.Id);
await service.PdvTakeOwnershipAsync(across, dv.Id);
await service.PdvPostEntryAsync(across, null, dv.Id);
await Supplement(across, nv.Id, "A");
settings.PktSince = Day(20);
await Verify(across, dv.Id, "A");
Check("BẬT lại: hồ sơ xác nhận sau khi bật thì chờ PDV chọn; hồ sơ đã hoàn tất giữ nguyên", "PdvPendingTransferPkt Completed", $"{St(across)} {St(offDirect)}");
Check("BẬT lại: tiêu chuẩn lại phải chuyển PKT, không lưu tại PDV", "chặn,OK", await All(
    () => service.PdvStoreAtPdvAsync(docs.L.First(x => x.Value.Status == DocumentStatus.PdvPendingTransferPkt && x.Value.WorkflowType == Standard).Key, null, dv.Id),
    () => service.PdvTransferToPktAsync(docs.L.First(x => x.Value.Status == DocumentStatus.PdvPendingTransferPkt && x.Value.WorkflowType == Standard).Key, null, dv.Id)));

// KPI theo cài đặt
settings.PktSince = null;
Check("KPI TẮT: PKH và PQLN giữ nguyên, bỏ lỗi PDV -> PKT", "ct3:KHDN:02/11-10/11:2 | tb:PQLN:12/11-17/11:2",
    await Kpi(Standard, Day(25), 11, Item("ct1", khdn, pqln, Day(4)), Item("ct3", khdn, pqln, Day(12)), Item("tb", pqln, pdv, Day(19))));
Check("KPI TẮT: không tính chậm chọn nơi lưu / chuyển PKT", "||", string.Join("|",
    await Storage(DocumentStatus.PdvPendingTransferPkt, null, null), await Storage(DocumentStatus.Completed, Day(13), null), await Storage(DocumentStatus.Completed, null, Day(16))));
Check("KPI TẮT: nội bộ PGD chỉ còn lỗi bổ sung trễ", "PGD_CD trễ 3 a (Nợ Tác nghiệp)", await PgdKpi(Day(18), Day(24)));
settings.PktSince = Day(10);
Check("KPI BẬT ngày 10: hồ sơ vào bước PKT ngày 9 -> không tính", "", await Storage(DocumentStatus.PdvPendingTransferPkt, null, null));
settings.PktSince = Day(9).AddHours(-2);
Check("KPI BẬT trước khi vào bước PKT -> tính như cũ", $"PDV hạn 12/11 trễ 12 {Choice}", await Storage(DocumentStatus.PdvPendingTransferPkt, null, null));
settings.PktSince = Day(20);
Check("KPI BẬT ngày 20: chưa xác nhận, đủ chứng từ từ 18 -> hạn tính từ ngày bật", "a:KHDN:02/11-13/11:3 | b:KHDN:02/11-13/11:11 | PKT:PDV:20/11-25/11:3",
    await Kpi(Direct, null, 11, Item("a", khdn, pdv, Day(18)), Item("b", khdn, pdv, Day(4), verified: false)));
Check("KPI BẬT: hồ sơ tiêu chuẩn tự hoàn tất lúc tắt -> không tính", "0 lỗi PDV",
    $"{(await Score(11, Doc("TD", Standard, Day(2), null, Item("ct", khdn, pqln, Day(4)), Item("m", pqln, pdv, Day(6))))).Violations.Count(v => v.FinalDepartmentCode == "PDV")} lỗi PDV");

Console.WriteLine(failed == 0 ? "\nTất cả đều đạt." : $"\n{failed} kiểm tra KHÔNG đạt.");
return failed == 0 ? 0 : 1;
