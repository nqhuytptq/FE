using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DebtManagement.Infrastructure.Repositories;

public class DebtDocumentRepository(AppDbContext db) : IDebtDocumentRepository
{
private static IQueryable<DebtDocument> Base(AppDbContext db) => db.DebtDocuments
        .Include(d => d.CurrentDepartment)
        .Include(d => d.CreatedByUser).ThenInclude(u => u!.Department)
        .Include(d => d.PqlnReceiver)
        .Include(d => d.PdvReceiver)
        .Include(d => d.PdvFinalVerifier)
        .Include(d => d.DebtItems).ThenInclude(i => i.SupplementedByUser)
        .Include(i => i.DebtItems).ThenInclude(i => i.SourceDepartment)
        .Include(i => i.DebtItems).ThenInclude(i => i.TargetDepartment)
        .Include(d => d.PdvFinalVerifier)
        .Include(d => d.PktReceiver)
        .Include(i => i.DebtItems).ThenInclude(i => i.CreatedByUser);

    public async Task<IReadOnlyList<DebtDocument>> GetAllAsync(
        string? status = null, Guid? departmentId = null, string? search = null)
    {
        // Không track: DbContext sống theo phiên Blazor, nếu track thì lần tải sau vẫn trả dữ liệu cũ.
        var q = Base(db).AsNoTrackingWithIdentityResolution();
        if (!string.IsNullOrEmpty(status))
            q = q.Where(d => d.Status == Enum.Parse<DocumentStatus>(status, true));
        if (departmentId.HasValue)
            q = q.Where(d => d.CurrentDepartmentId == departmentId);
        if (!string.IsNullOrEmpty(search))
            q = q.Where(d => d.CustomerName.Contains(search) || d.DocumentNumber.Contains(search));
        return await q.OrderByDescending(d => d.CreatedAt).ToListAsync();
    }

   public async Task<bool> TryTakePqlnOwnershipAsync(Guid id, Guid staffUserId, DateTime receivedAt)
    {
        var affected = await db.DebtDocuments
            .Where(d => d.Id == id
                    && d.Status == DocumentStatus.PqlnPendingReceive)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.PqlnReceiverId, staffUserId)
                .SetProperty(d => d.PqlnReceivedAt, receivedAt)
                .SetProperty(d => d.Status, DocumentStatus.PqlnReceived)
                .SetProperty(d => d.UpdatedAt, receivedAt));

        if (affected > 0)
        {
            var tracked = db.ChangeTracker.Entries<DebtDocument>()
                .FirstOrDefault(e => e.Entity.Id == id);
            if (tracked != null)
            {
                await tracked.ReloadAsync();
                await tracked.Reference(d => d.PqlnReceiver).LoadAsync();
            }
        }

        return affected > 0;
    }

    public async Task<bool> TryTakePdvOwnershipAsync(Guid id, Guid staffUserId, DateTime receivedAt)
    {
        var affected = await db.DebtDocuments
            .Where(d => d.Id == id
                    && d.Status == DocumentStatus.PdvPendingReceive)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.PdvReceiverId, staffUserId)
                .SetProperty(d => d.PdvReceivedAt, receivedAt)
                .SetProperty(d => d.Status, DocumentStatus.PdvReceived)
                .SetProperty(d => d.UpdatedAt, receivedAt));

        if (affected > 0)
        {
            var tracked = db.ChangeTracker.Entries<DebtDocument>()
                .FirstOrDefault(e => e.Entity.Id == id);
            if (tracked != null)
            {
                await tracked.ReloadAsync();
                await tracked.Reference(d => d.PdvReceiver).LoadAsync();
            }
        }

        return affected > 0;
    }

    public async Task<DebtDocument?> GetByIdAsync(Guid id)
        => await Base(db).FirstOrDefaultAsync(d => d.Id == id);

    public async Task<DebtDocument?> GetDetailByIdAsync(Guid id)
        => await Base(db).FirstOrDefaultAsync(d => d.Id == id);

    public async Task<DebtDocument?> GetDetailForReadAsync(Guid id)
        => await Base(db).AsNoTrackingWithIdentityResolution().FirstOrDefaultAsync(d => d.Id == id);

    // UPDATE không đổi giá trị chỉ để giữ khóa dòng: chạy được trên cả MySQL và SQL Server.
    public async Task LockForUpdateAsync(Guid id)
        => await db.DebtDocuments.Where(d => d.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.UpdatedAt, d => d.UpdatedAt));

    public async Task<IReadOnlyList<CirculationHistory>> GetHistoryAsync(Guid documentId)
        => await db.CirculationHistory
            .Include(h => h.FromDepartment)
            .Include(h => h.ToDepartment)
            .Include(h => h.PerformedByUser)
            .Where(h => h.DebtDocumentId == documentId)
            .OrderBy(h => h.CreatedAt)
            .ToListAsync();

    public async Task<IReadOnlyList<DocumentEditLog>> GetEditLogsAsync(Guid documentId)
        => await db.DocumentEditLogs
            .Include(l => l.EditedByUser)
            .Where(l => l.DebtDocumentId == documentId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync();

    public async Task<IReadOnlyList<DebtItem>> GetDebtItemsAsync(Guid documentId)
        => await db.DebtItems
            .Include(i => i.SupplementedByUser)
            .Include(i => i.SourceDepartment)
            .Include(i => i.TargetDepartment)
            .Include(i => i.CreatedByUser)
            .Where(i => i.DebtDocumentId == documentId)
            .ToListAsync();

    public async Task AddAsync(DebtDocument document) { db.DebtDocuments.Add(document); await db.SaveChangesAsync(); }
    public async Task UpdateAsync(DebtDocument document) { document.UpdatedAt = DateTime.UtcNow; db.DebtDocuments.Update(document); await db.SaveChangesAsync(); }
    public async Task DeleteAsync(Guid id) { var d = await db.DebtDocuments.FindAsync(id); if (d != null) { db.DebtDocuments.Remove(d); await db.SaveChangesAsync(); } }
    public async Task AddCirculationEntryAsync(CirculationHistory e) { db.CirculationHistory.Add(e); await db.SaveChangesAsync(); }
    public async Task AddEditLogAsync(DocumentEditLog l) { db.DocumentEditLogs.Add(l); await db.SaveChangesAsync(); }
    public async Task AddDebtItemsAsync(IEnumerable<DebtItem> items) { db.DebtItems.AddRange(items); await db.SaveChangesAsync(); }
    public async Task RemoveDebtItemsAsync(Guid documentId) { var items = await db.DebtItems.Where(i => i.DebtDocumentId == documentId).ToListAsync(); if (items.Count > 0) { db.DebtItems.RemoveRange(items); await db.SaveChangesAsync(); } }
    public async Task UpdateDebtItemAsync(DebtItem item) { db.DebtItems.Update(item); await db.SaveChangesAsync(); }
    public Task ExecuteInTransactionAsync(Func<Task> action)
        => ExecuteInTransactionAsync(async () => { await action(); return true; });

    public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action)
    {
        // Đã có transaction bao ngoài -> dùng chung, không mở transaction lồng nhau
        if (db.Database.CurrentTransaction != null)
            return await action();

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            // Bỏ dữ liệu các lần đọc trước của phiên để thao tác luôn đọc lại bản mới nhất từ DB.
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            try
            {
                var result = await action();
                await tx.CommitAsync();
                return result;
            }
            catch
            {
                await tx.RollbackAsync();
                // DbContext sống lâu (Blazor Server circuit): bỏ các thay đổi đang track
                // để lần SaveChanges sau không ghi lại dữ liệu của thao tác đã rollback.
                db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    public async Task DeleteDebtItemAsync(Guid itemId) { var item = await db.DebtItems.FindAsync(itemId); if (item != null) { db.DebtItems.Remove(item); await db.SaveChangesAsync(); } }
}