using DebtManagement.Application.Interfaces;
using DebtManagement.Infrastructure.Data;
using DebtManagement.Shared.DTOs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DebtManagement.BlazorApp.Testing;

public static class WorkflowTestRunner
{
    public const string DefaultPassword = "Vcb@123456";

    private record RequestedUserSpec(string Key, string DeptCode, string Role, string Email, string FullName);
    private record TestResult(string Code, string Name, bool Passed, string Detail);

    public static async Task RunAllAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var userService = services.GetRequiredService<IUserService>();
        var docService = services.GetRequiredService<IDebtDocumentService>();

        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("==========================================================================");
        Console.WriteLine(" VCB DEBT MANAGEMENT - KIỂM THỬ TỰ ĐỘNG LUỒNG HỒ SƠ & CHỨNG TỪ NỢ");
        Console.WriteLine("==========================================================================");

        // 1. Tạo 6 tài khoản theo yêu cầu + tái sử dụng user có sẵn cho KHDN, PQLN, PDV
        var users = await PrepareUsersAsync(db, userService);

        Console.WriteLine("\n[TÀI KHOẢN SỬ DỤNG TRONG KỊCH BẢN TEST]");
        foreach (var kv in users.OrderBy(x => x.Key))
        {
            Console.WriteLine($"  - {kv.Key,-12} | {kv.Value.DepartmentCode,-7} | {kv.Value.Role,-7} | {kv.Value.Email,-32} | {kv.Value.Name}");
        }

        var results = new List<TestResult>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

        async Task<DebtDocumentDetailDto> CreateDocAsync(
            AppUserDto creator,
            string customerName,
            string customerType,
            string workflowType,
            DateOnly issueDate,
            DateOnly dueDate,
            List<CreateDebtItemRequest>? items = null,
            string priority = "normal")
        {
            var created = await docService.CreateAsync(new CreateDebtDocumentRequest
            {
                CustomerName = customerName,
                CustomerCif = Random.Shared.Next(10000000, 99999999).ToString(),
                CustomerType = customerType,
                WorkflowType = workflowType,
                IssueDate = issueDate.ToString("yyyy-MM-dd"),
                DueDate = dueDate.ToString("yyyy-MM-dd"),
                Priority = priority,
                Notes = "[AUTO-TEST] Dữ liệu kiểm thử tự động",
                HasDebtDocuments = items != null && items.Count > 0,
                DebtItems = items ?? new List<CreateDebtItemRequest>()
            }, creator.Id);

            return (await docService.GetByIdAsync(created.Id, creator.Id))!;
        }

        async Task RunCaseAsync(string code, string name, Func<Task<string>> body)
        {
            try
            {
                var detail = await body();
                results.Add(new TestResult(code, name, true, detail));
            }
            catch (Exception ex)
            {
                results.Add(new TestResult(code, name, false, ex.Message));
            }
        }

        // =====================================================================
        // TC01: Luồng chuẩn PGD_LLQ -> PQLN -> PDV (Không nợ chứng từ)
        // =====================================================================
        await RunCaseAsync("TC01", "Luồng chuẩn PGD_LLQ -> PQLN -> PDV (Không nợ chứng từ)", async () =>
        {
            var doc = await CreateDocAsync(
                users["LLQ_NV"],
                "Công ty TNHH Thương mại Tây Hồ (TC01)",
                "company",
                "pkh_pqln_pdv",
                today,
                today.AddDays(5));

            AssertEqual("PkhPendingSup", doc.Status, "Khởi tạo tại PGD_LLQ");

            await docService.PkhSupApproveAsync(doc.Id, "SUP PGD LLQ duyệt", users["LLQ_SUP"].Id);
            await docService.PqlnTakeOwnershipAsync(doc.Id, users["PQLN_NV"].Id);
            await docService.PqlnSubmitSupAsync(doc.Id, "Trình SUP PQLN", users["PQLN_NV"].Id);
            await docService.PqlnSupApproveAsync(doc.Id, "SUP PQLN duyệt", users["PQLN_SUP"].Id);
            await docService.PdvTakeOwnershipAsync(doc.Id, users["PDV_NV"].Id);
            await docService.PdvPostEntryAsync(doc.Id, "Đi bút toán giải ngân", users["PDV_NV"].Id);
            await docService.PdvSupApproveAsync(doc.Id, "SUP PDV duyệt hoàn tất", users["PDV_SUP"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["LLQ_NV"].Id))!;
            AssertEqual("Completed", doc.Status, "Hoàn tất luồng chuẩn");
            return $"HS {doc.DocumentNumber} | {users["LLQ_NV"].Name} -> {users["LLQ_SUP"].Name} -> PQLN -> PDV => Completed";
        });

        // =====================================================================
        // TC02: Luồng chuyển thẳng PGD_LLQ -> PDV | Trả chứng từ nợ ĐÚNG HẠN
        // =====================================================================
        await RunCaseAsync("TC02", "Luồng chuyển thẳng PGD_LLQ -> PDV | Trả chứng từ nợ ĐÚNG HẠN", async () =>
        {
            var dueDate = today.AddDays(5); // Hạn còn 5 ngày -> bổ sung ngay là ĐÚNG HẠN
            var items = new List<CreateDebtItemRequest>
            {
                new() { ItemName = "Bản chính Giấy chứng nhận đăng ký xe ô tô", TargetDepartmentCode = "PDV" }
            };

            var doc = await CreateDocAsync(
                users["LLQ_NV"],
                "Nguyễn Hoàng Nam - Chuyển thẳng PDV Đúng hạn (TC02)",
                "individual",
                "pkh_pdv",
                today,
                dueDate,
                items);

            await docService.PkhSupApproveAsync(doc.Id, "SUP PGD LLQ duyệt chuyển thẳng PDV", users["LLQ_SUP"].Id);
            doc = (await docService.GetByIdAsync(doc.Id, users["PDV_NV"].Id))!;
            AssertEqual("PdvPendingReceive", doc.Status, "Nhảy thẳng sang PDV");

            await docService.PdvTakeOwnershipAsync(doc.Id, users["PDV_NV"].Id);
            await docService.PdvPostEntryAsync(doc.Id, "Đi bút toán (còn nợ chứng từ PDV)", users["PDV_NV"].Id);
            await docService.PdvSupApproveAsync(doc.Id, "SUP PDV duyệt bút toán", users["PDV_SUP"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["LLQ_NV"].Id))!;
            AssertEqual("PdvEntryApproved", doc.Status, "Chờ bổ sung chứng từ");

            // Lê Minh Tùng bổ sung chứng từ trước hạn
            var itemId = doc.DebtItems.Single().Id;
            await docService.SupplementItemsAsync(doc.Id, new SupplementItemsRequest(new List<Guid> { itemId }, "Nộp bản chính đăng ký xe đúng hạn"), users["LLQ_NV"].Id);
            await docService.VerifySupplementItemsAsync(doc.Id, new VerifySupplementItemsRequest(new List<Guid> { itemId }), users["PDV_NV"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["LLQ_NV"].Id))!;
            var item = doc.DebtItems.Single();
            var suppDate = DateOnly.FromDateTime(item.SupplementedAt!.Value.AddHours(7));
            if (suppDate > dueDate)
                throw new Exception($"Kỳ vọng đúng hạn (<= {dueDate}) nhưng thực tế là {suppDate}");

            AssertEqual("Completed", doc.Status, "Tự động hoàn tất sau khi đủ chứng từ");
            return $"HS {doc.DocumentNumber} | Hạn: {dueDate:dd/MM/yyyy} | Bổ sung: {suppDate:dd/MM/yyyy} (ĐÚNG HẠN) => Completed";
        });

        // =====================================================================
        // TC03: Luồng chuẩn PGD_CD -> PQLN -> PDV | Nợ chứng từ 2 tầng ĐÚNG HẠN
        // =====================================================================
        await RunCaseAsync("TC03", "Luồng chuẩn PGD_CD -> PQLN -> PDV | Nợ 2 tầng ĐÚNG HẠN", async () =>
        {
            var dueDate = today.AddDays(7);
            var items = new List<CreateDebtItemRequest>
            {
                new() { ItemName = "BCTC kiểm toán năm 2025 (Nợ PQLN)", TargetDepartmentCode = "PQLN" },
                new() { ItemName = "Hợp đồng mua bán hàng hóa gốc (Nợ PDV)", TargetDepartmentCode = "PDV" }
            };

            var doc = await CreateDocAsync(
                users["CD_NV"],
                "Công ty CP Xây dựng Cửa Đông (TC03)",
                "company",
                "pkh_pqln_pdv",
                today,
                dueDate,
                items);

            await docService.PkhSupApproveAsync(doc.Id, "SUP PGD CD duyệt", users["CD_SUP"].Id);
            await docService.PqlnTakeOwnershipAsync(doc.Id, users["PQLN_NV"].Id);

            // PQLN tạo thêm 1 chứng từ nợ riêng của PQLN (nợ PDV)
            await docService.AddDebtItemsAsync(doc.Id, new AddDebtItemsRequest(
                new List<CreateDebtItemRequest>
                {
                    new() { ItemName = "Biên bản định giá lại TSBĐ (Nợ PDV)", TargetDepartmentCode = "PDV" }
                },
                "PQLN bổ sung danh mục nợ chứng từ"), users["PQLN_NV"].Id);

            await docService.PqlnSubmitSupAsync(doc.Id, "Trình SUP PQLN", users["PQLN_NV"].Id);
            await docService.PqlnSupApproveAsync(doc.Id, "SUP PQLN duyệt", users["PQLN_SUP"].Id);
            await docService.PdvTakeOwnershipAsync(doc.Id, users["PDV_NV"].Id);
            await docService.PdvPostEntryAsync(doc.Id, "Đi bút toán", users["PDV_NV"].Id);
            await docService.PdvSupApproveAsync(doc.Id, "SUP PDV duyệt bút toán", users["PDV_SUP"].Id);

            // Nguyễn Tiến Thụ (PGD_CD) bổ sung 2 chứng từ đúng hạn
            var cdDoc = (await docService.GetByIdAsync(doc.Id, users["CD_NV"].Id))!;
            var itemPqln = cdDoc.DebtItems.First(x => x.TargetDepartmentCode == "PQLN");
            var itemPdv = cdDoc.DebtItems.First(x => x.TargetDepartmentCode == "PDV");

            await docService.SupplementItemsAsync(doc.Id, new SupplementItemsRequest(new List<Guid> { itemPqln.Id, itemPdv.Id }, "PGD CD nộp đủ 2 chứng từ đúng hạn"), users["CD_NV"].Id);
            await docService.VerifySupplementItemsAsync(doc.Id, new VerifySupplementItemsRequest(new List<Guid> { itemPqln.Id }), users["PQLN_NV"].Id);
            await docService.VerifySupplementItemsAsync(doc.Id, new VerifySupplementItemsRequest(new List<Guid> { itemPdv.Id }), users["PDV_NV"].Id);

            // PQLN bổ sung chứng từ thứ 3 đúng hạn -> Hồ sơ hoàn tất
            var pqlnDoc = (await docService.GetByIdAsync(doc.Id, users["PQLN_NV"].Id))!;
            var pqlnOwnItem = pqlnDoc.DebtItems.First(x => x.SourceDepartmentCode == "PQLN");
            await docService.SupplementItemsAsync(doc.Id, new SupplementItemsRequest(new List<Guid> { pqlnOwnItem.Id }, "PQLN nộp biên bản định giá đúng hạn"), users["PQLN_NV"].Id);
            await docService.VerifyPqlnSupplementItemsAsync(doc.Id, new VerifyPqlnSupplementItemsRequest(new List<Guid> { pqlnOwnItem.Id }), users["PDV_NV"].Id);

            var finalDoc = (await docService.GetByIdAsync(doc.Id, users["CD_NV"].Id))!;
            AssertEqual("Completed", finalDoc.Status, "Hoàn tất 3/3 chứng từ 2 tầng");
            return $"HS {finalDoc.DocumentNumber} | Đủ 3/3 chứng từ (2 PGD_CD + 1 PQLN) ĐÚNG HẠN => Completed";
        });

        // =====================================================================
        // TC04: Luồng chuyển thẳng KHBL -> PDV | Trả chứng từ nợ TRỄ HẠN
        // =====================================================================
        await RunCaseAsync("TC04", "Luồng chuyển thẳng KHBL -> PDV | Trả chứng từ nợ TRỄ HẠN", async () =>
        {
            var issueDate = today.AddDays(-10);
            var dueDate = today.AddDays(-3); // Đã quá hạn 3 ngày -> bổ sung lúc này là TRỄ HẠN
            var items = new List<CreateDebtItemRequest>
            {
                new() { ItemName = "Bản sao công chứng Sổ hộ khẩu / VNeID", TargetDepartmentCode = "PDV" },
                new() { ItemName = "Xác nhận lương 3 tháng gần nhất", TargetDepartmentCode = "PDV" }
            };

            var doc = await CreateDocAsync(
                users["KHBL_NV"],
                "Lê Thị Thu Hà - Vay tiêu dùng Trễ hạn (TC04)",
                "individual",
                "pkh_pdv",
                issueDate,
                dueDate,
                items,
                priority: "urgent");

            await docService.PkhSupApproveAsync(doc.Id, "SUP KHBL duyệt thẳng PDV", users["KHBL_SUP"].Id);
            await docService.PdvTakeOwnershipAsync(doc.Id, users["PDV_NV"].Id);
            await docService.PdvPostEntryAsync(doc.Id, "Đi bút toán", users["PDV_NV"].Id);
            await docService.PdvSupApproveAsync(doc.Id, "SUP PDV duyệt bút toán", users["PDV_SUP"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["KHBL_NV"].Id))!;
            var ids = doc.DebtItems.Select(x => x.Id).ToList();

            // Phạm Hồng Quân bổ sung muộn sau hạn 3 ngày
            await docService.SupplementItemsAsync(doc.Id, new SupplementItemsRequest(ids, "KHBL bổ sung chứng từ (quá hạn 3 ngày)"), users["KHBL_NV"].Id);
            await docService.VerifySupplementItemsAsync(doc.Id, new VerifySupplementItemsRequest(ids), users["PDV_NV"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["KHBL_NV"].Id))!;
            var suppDate = DateOnly.FromDateTime(doc.DebtItems.First().SupplementedAt!.Value.AddHours(7));
            var lateDays = suppDate.DayNumber - dueDate.DayNumber;
            if (lateDays <= 0)
                throw new Exception($"Kỳ vọng bổ sung trễ hạn (> {dueDate}) nhưng lại đúng hạn.");

            AssertEqual("Completed", doc.Status, "Hoàn tất sau khi bổ sung trễ hạn");
            return $"HS {doc.DocumentNumber} | Hạn: {dueDate:dd/MM/yyyy} | Bổ sung: {suppDate:dd/MM/yyyy} (TRỄ {lateDays} NGÀY) => Completed";
        });

        // =====================================================================
        // TC05: Luồng chuẩn KHDN -> PQLN -> PDV | Trả chứng từ nợ TRỄ HẠN
        // =====================================================================
        await RunCaseAsync("TC05", "Luồng chuẩn KHDN -> PQLN -> PDV | Trả chứng từ nợ TRỄ HẠN", async () =>
        {
            var issueDate = today.AddDays(-14);
            var dueDate = today.AddDays(-5); // Quá hạn 5 ngày
            var items = new List<CreateDebtItemRequest>
            {
                new() { ItemName = "Nghị quyết HĐQT phê duyệt hạn mức tín dụng", TargetDepartmentCode = "PQLN" }
            };

            var doc = await CreateDocAsync(
                users["KHDN_NV"],
                "Tổng Công ty Cơ khí Hà Nội - KHDN Trễ hạn (TC05)",
                "company",
                "pkh_pqln_pdv",
                issueDate,
                dueDate,
                items,
                priority: "high");

            await docService.PkhSupApproveAsync(doc.Id, "SUP KHDN duyệt", users["KHDN_SUP"].Id);
            await docService.PqlnTakeOwnershipAsync(doc.Id, users["PQLN_NV"].Id);
            await docService.PqlnSubmitSupAsync(doc.Id, "Trình SUP PQLN", users["PQLN_NV"].Id);
            await docService.PqlnSupApproveAsync(doc.Id, "SUP PQLN duyệt", users["PQLN_SUP"].Id);
            await docService.PdvTakeOwnershipAsync(doc.Id, users["PDV_NV"].Id);
            await docService.PdvPostEntryAsync(doc.Id, "Đi bút toán", users["PDV_NV"].Id);
            await docService.PdvSupApproveAsync(doc.Id, "SUP PDV duyệt bút toán", users["PDV_SUP"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["KHDN_NV"].Id))!;
            var itemId = doc.DebtItems.Single().Id;
            await docService.SupplementItemsAsync(doc.Id, new SupplementItemsRequest(new List<Guid> { itemId }, "KHDN bổ sung Nghị quyết HĐQT (trễ 5 ngày)"), users["KHDN_NV"].Id);
            await docService.VerifySupplementItemsAsync(doc.Id, new VerifySupplementItemsRequest(new List<Guid> { itemId }), users["PQLN_NV"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["KHDN_NV"].Id))!;
            var suppDate = DateOnly.FromDateTime(doc.DebtItems.Single().SupplementedAt!.Value.AddHours(7));
            var lateDays = suppDate.DayNumber - dueDate.DayNumber;
            AssertEqual("Completed", doc.Status, "Hoàn tất trễ hạn KHDN");
            return $"HS {doc.DocumentNumber} ({users["KHDN_NV"].Name}) | Hạn: {dueDate:dd/MM/yyyy} | Bổ sung: {suppDate:dd/MM/yyyy} (TRỄ {lateDays} NGÀY)";
        });

        // =====================================================================
        // TC06: Hồ sơ ĐANG NỢ CHỨNG TỪ QUÁ HẠN (Chưa bổ sung - giữ nguyên PdvEntryApproved)
        // =====================================================================
        await RunCaseAsync("TC06", "Hồ sơ đang nợ chứng từ QUÁ HẠN chưa bổ sung (PGD_CD)", async () =>
        {
            var dueDate = today.AddDays(-2);
            var items = new List<CreateDebtItemRequest>
            {
                new() { ItemName = "Giấy phép xây dựng bản chính (Đang quá hạn)", TargetDepartmentCode = "PQLN" },
                new() { ItemName = "Chứng thư bảo lãnh thực hiện HĐ (Đang quá hạn)", TargetDepartmentCode = "PDV" }
            };

            var doc = await CreateDocAsync(
                users["CD_NV"],
                "Công ty TNHH BĐS Hồ Tây - Đang quá hạn bổ sung (TC06)",
                "company",
                "pkh_pqln_pdv",
                today.AddDays(-9),
                dueDate,
                items,
                priority: "urgent");

            await docService.PkhSupApproveAsync(doc.Id, "SUP PGD CD duyệt", users["CD_SUP"].Id);
            await docService.PqlnTakeOwnershipAsync(doc.Id, users["PQLN_NV"].Id);
            await docService.PqlnSubmitSupAsync(doc.Id, "Trình SUP PQLN", users["PQLN_NV"].Id);
            await docService.PqlnSupApproveAsync(doc.Id, "SUP PQLN duyệt", users["PQLN_SUP"].Id);
            await docService.PdvTakeOwnershipAsync(doc.Id, users["PDV_NV"].Id);
            await docService.PdvPostEntryAsync(doc.Id, "Đi bút toán", users["PDV_NV"].Id);
            await docService.PdvSupApproveAsync(doc.Id, "SUP PDV duyệt bút toán", users["PDV_SUP"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["CD_NV"].Id))!;
            AssertEqual("PdvEntryApproved", doc.Status, "Giữ ở PdvEntryApproved do chưa bổ sung");
            return $"HS {doc.DocumentNumber} | Trạng thái: {doc.Status} | Quá hạn 2 ngày (Hạn: {dueDate:dd/MM/yyyy}) - Hiển thị cảnh báo đỏ trên UI";
        });

        // =====================================================================
        // TC07: Từ chối chứng từ bổ sung sai & Bổ sung lại đúng hạn (KHBL)
        // =====================================================================
        await RunCaseAsync("TC07", "PQLN từ chối chứng từ bổ sung sai -> KHBL nộp lại đúng hạn", async () =>
        {
            var dueDate = today.AddDays(4);
            var items = new List<CreateDebtItemRequest>
            {
                new() { ItemName = "Hợp đồng thế chấp quyền sử dụng đất", TargetDepartmentCode = "PQLN" }
            };

            var doc = await CreateDocAsync(
                users["KHBL_NV"],
                "Đặng Văn Hùng - Từ chối & Nộp lại chứng từ (TC07)",
                "individual",
                "pkh_pqln_pdv",
                today,
                dueDate,
                items);

            await docService.PkhSupApproveAsync(doc.Id, "SUP KHBL duyệt", users["KHBL_SUP"].Id);
            await docService.PqlnTakeOwnershipAsync(doc.Id, users["PQLN_NV"].Id);

            var itemId = doc.DebtItems.Single().Id;
            await docService.SupplementItemsAsync(doc.Id, new SupplementItemsRequest(new List<Guid> { itemId }, "Nộp bản scan chưa công chứng"), users["KHBL_NV"].Id);
            await docService.RejectSupplementItemAsync(doc.Id, itemId, new RejectSupplementItemRequest("Thiếu dấu công chứng và chữ ký bên thế chấp"), users["PQLN_NV"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["KHBL_NV"].Id))!;
            if (doc.DebtItems.Single().IsSupplemented)
                throw new Exception("Sau khi từ chối, IsSupplemented phải trở về false.");

            // Phạm Hồng Quân bổ sung lại bản chuẩn đúng hạn
            await docService.SupplementItemsAsync(doc.Id, new SupplementItemsRequest(new List<Guid> { itemId }, "Đã nộp bản chính có công chứng"), users["KHBL_NV"].Id);
            await docService.VerifySupplementItemsAsync(doc.Id, new VerifySupplementItemsRequest(new List<Guid> { itemId }), users["PQLN_NV"].Id);

            doc = (await docService.GetByIdAsync(doc.Id, users["KHBL_NV"].Id))!;
            AssertEqual(true, doc.DebtItems.Single().IsVerifiedByPqln, "PQLN xác nhận sau lần nộp lại");
            return $"HS {doc.DocumentNumber} | Từ chối bản lỗi -> Reset -> Nộp lại trước hạn {dueDate:dd/MM/yyyy} => PQLN đã xác nhận";
        });

        // =====================================================================
        // TC08: Kiểm tra cô lập quyền duyệt giữa PGD_LLQ, PGD_CD và KHBL
        // =====================================================================
        await RunCaseAsync("TC08", "Cô lập quyền duyệt chéo giữa PGD_LLQ, PGD_CD và KHBL", async () =>
        {
            var doc = await CreateDocAsync(
                users["LLQ_NV"],
                "Công ty TNHH Kiểm tra Phân quyền (TC08)",
                "company",
                "pkh_pqln_pdv",
                today,
                today.AddDays(6));

            bool blockedCd = false, blockedKhbl = false;
            try { await docService.PkhSupApproveAsync(doc.Id, "Duyệt chéo từ PGD_CD", users["CD_SUP"].Id); }
            catch { blockedCd = true; }

            try { await docService.PkhSupApproveAsync(doc.Id, "Duyệt chéo từ KHBL", users["KHBL_SUP"].Id); }
            catch { blockedKhbl = true; }

            if (!blockedCd || !blockedKhbl)
                throw new Exception("LỖI PHÂN QUYỀN: SUP phòng khác duyệt được hồ sơ của PGD_LLQ!");

            await docService.PkhSupApproveAsync(doc.Id, "Nguyễn Viết Lê duyệt đúng phòng PGD_LLQ", users["LLQ_SUP"].Id);
            doc = (await docService.GetByIdAsync(doc.Id, users["LLQ_NV"].Id))!;
            AssertEqual("PqlnPendingReceive", doc.Status, "SUP PGD_LLQ duyệt thành công");
            return $"Chặn Đào Tuyết Mai (PGD_CD) & Hoàng Thị Kim Tuyến (KHBL) OK; Nguyễn Viết Lê (PGD_LLQ) duyệt thành công";
        });

        // =====================================================================
        // TC09: Trả lại hồ sơ nội bộ & Gửi lại (PGD_CD: Đào Tuyết Mai <-> Nguyễn Tiến Thụ)
        // =====================================================================
        await RunCaseAsync("TC09", "Trả lại hồ sơ & Gửi lại tại PGD_CD (Đào Tuyết Mai <-> Nguyễn Tiến Thụ)", async () =>
        {
            var doc = await CreateDocAsync(
                users["CD_NV"],
                "Công ty TNHH Dịch vụ Tràng An (TC09)",
                "company",
                "pkh_pqln_pdv",
                today,
                today.AddDays(5));

            await docService.ReturnByCodeAsync(doc.Id, "PGD_CD", "Sai mã CIF khách hàng, đề nghị kiểm tra lại", users["CD_SUP"].Id);
            doc = (await docService.GetByIdAsync(doc.Id, users["CD_NV"].Id))!;
            AssertEqual("ReturnedToPkh", doc.Status, "Trả về NV PGD_CD");

            await docService.ResubmitPkhAsync(doc.Id, "Đã sửa đúng mã CIF", users["CD_NV"].Id);
            doc = (await docService.GetByIdAsync(doc.Id, users["CD_NV"].Id))!;
            AssertEqual("PkhPendingSup", doc.Status, "Gửi lại SUP PGD_CD");
            return $"HS {doc.DocumentNumber} | Đào Tuyết Mai trả lại -> Nguyễn Tiến Thụ sửa & gửi lại => PkhPendingSup";
        });

        // =====================================================================
        // TC10: Tạo sẵn bộ hồ sơ đang chờ xử lý cho cả 6 tài khoản mới để test UI
        // =====================================================================
        await RunCaseAsync("TC10", "Tạo bộ hồ sơ chờ duyệt thực tế cho 6 tài khoản mới trên Web UI", async () =>
        {
            await CreateDocAsync(users["LLQ_NV"], "[CHỜ DUYỆT] HS vay vốn - PGD Lạc Long Quân", "company", "pkh_pqln_pdv", today, today.AddDays(5));
            await CreateDocAsync(users["CD_NV"], "[CHỜ DUYỆT] HS bảo lãnh - PGD Cửa Đông", "company", "pkh_pdv", today, today.AddDays(4));
            await CreateDocAsync(users["KHBL_NV"], "[CHỜ DUYỆT] HS vay mua nhà - KHBL", "individual", "pkh_pqln_pdv", today, today.AddDays(6));

            return "Đã tạo 3 hồ sơ chờ duyệt tại PGD_LLQ, PGD_CD và KHBL để đăng nhập kiểm tra trên trình duyệt";
        });

        // In bảng kết quả tổng hợp
        Console.WriteLine("\n==========================================================================");
        Console.WriteLine(" KẾT QUẢ CHẠY KIỂM THỬ TỰ ĐỘNG");
        Console.WriteLine("==========================================================================");
        foreach (var r in results)
        {
            var statusTag = r.Passed ? "[PASS]" : "[FAIL]";
            Console.WriteLine($"{statusTag} {r.Code} - {r.Name}");
            Console.WriteLine($"       -> {r.Detail}");
        }

        var passCount = results.Count(x => x.Passed);
        Console.WriteLine("--------------------------------------------------------------------------");
        Console.WriteLine($" TỔNG KẾT: {passCount}/{results.Count} PASS | {results.Count - passCount} FAIL");
        Console.WriteLine("==========================================================================\n");
    }

    private static async Task<Dictionary<string, AppUserDto>> PrepareUsersAsync(AppDbContext db, IUserService userService)
    {
        var requestedSpecs = new List<RequestedUserSpec>
        {
            new("LLQ_SUP",  "PGD_LLQ", "manager", "lenv.tah@vietcombank.com.vn",     "Nguyễn Viết Lê"),
            new("LLQ_NV",   "PGD_LLQ", "staff",   "tunglm.tah@vietcombank.com.vn",   "Lê Minh Tùng"),
            new("CD_SUP",   "PGD_CD",  "manager", "maidt.tah@vietcombank.com.vn",    "Đào Tuyết Mai"),
            new("CD_NV",    "PGD_CD",  "staff",   "thunt.tah@vietcombank.com.vn",    "Nguyễn Tiến Thụ"),
            new("KHBL_SUP", "KHBL",    "manager", "tuyenhtk.tah@vietcombank.com.vn", "Hoàng Thị Kim Tuyến"),
            new("KHBL_NV",  "KHBL",    "staff",   "quanph.tah@vietcombank.com.vn",   "Phạm Hồng Quân"),
        };

        var depts = await db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id);
        var allUsers = (await userService.GetAllAsync()).ToList();
        var result = new Dictionary<string, AppUserDto>();

        // 1. Tạo hoặc cập nhật 6 tài khoản được chỉ định
        foreach (var spec in requestedSpecs)
        {
            if (!depts.TryGetValue(spec.DeptCode, out var deptId))
                throw new InvalidOperationException($"Không tìm thấy phòng ban '{spec.DeptCode}' trong DB.");

            var existing = allUsers.FirstOrDefault(u => string.Equals(u.Email, spec.Email, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                var created = await userService.CreateAsync(new CreateUserRequest(
                    spec.FullName,
                    spec.Email,
                    DefaultPassword,
                    deptId,
                    spec.Role));
                result[spec.Key] = created;
                allUsers.Add(created);
            }
            else
            {
                await userService.UpdateAsync(existing.Id, new UpdateUserRequest(
                    spec.FullName,
                    deptId,
                    spec.Role,
                    true,
                    null));
                var refreshed = (await userService.GetAllAsync()).First(u => u.Id == existing.Id);
                result[spec.Key] = refreshed;
            }
        }

        // 2. Lấy các tài khoản có sẵn trong DB cho KHDN, PQLN, PDV
        AppUserDto PickExisting(string deptCode, string role, string? fallbackDept = null)
        {
            var found = allUsers.FirstOrDefault(u =>
                u.IsActive
                && string.Equals(u.DepartmentCode, deptCode, StringComparison.OrdinalIgnoreCase)
                && string.Equals(u.Role, role, StringComparison.OrdinalIgnoreCase));

            if (found == null && !string.IsNullOrEmpty(fallbackDept))
            {
                found = allUsers.FirstOrDefault(u =>
                    u.IsActive
                    && string.Equals(u.DepartmentCode, fallbackDept, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(u.Role, role, StringComparison.OrdinalIgnoreCase));
            }

            if (found == null)
                throw new InvalidOperationException($"Không tìm thấy tài khoản hoạt động có sẵn cho phòng '{deptCode}' với vai trò '{role}'.");

            return found;
        }

        result["KHDN_NV"] = PickExisting("KHDN", "staff", fallbackDept: "PKH");
        result["KHDN_SUP"] = PickExisting("KHDN", "manager", fallbackDept: "PKH");
        result["PQLN_NV"] = PickExisting("PQLN", "staff");
        result["PQLN_SUP"] = PickExisting("PQLN", "manager");
        result["PDV_NV"] = PickExisting("PDV", "staff");
        result["PDV_SUP"] = PickExisting("PDV", "manager");

        return result;
    }

    private static void AssertEqual<T>(T expected, T actual, string step)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Sai trạng thái tại [{step}]: mong đợi '{expected}', thực tế '{actual}'.");
    }
}