using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DebtManagement.Infrastructure.Repositories;

public class ProgressRecordRepository(AppDbContext db) : IProgressRecordRepository
{
    public async Task<IReadOnlyList<ProgressRecord>> GetAllAsync()
        => await db.ProgressRecords.AsNoTracking().ToListAsync();

    public async Task<IReadOnlyList<ProgressRecord>> GetByDocumentAsync(Guid documentId)
        => await db.ProgressRecords.AsNoTracking()
            .Where(x => x.SourceDocumentId == documentId).ToListAsync();

    public Task<int> CountActiveDueByAsync(DateOnly date)
        => db.ProgressRecords.CountAsync(x => x.Status == "active" && x.DueDate <= date);

    public async Task<ProgressRecord?> GetForUpdateAsync(Guid id)
    {
        await db.ProgressRecords.Where(x => x.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, x => x.Status));
        return await db.ProgressRecords.FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<IReadOnlyList<ProgressRecordLog>> GetLogsAsync(Guid id)
        => await db.ProgressRecordLogs.AsNoTracking()
            .Where(x => x.ProgressRecordId == id)
            .OrderByDescending(x => x.CreatedAt).ToListAsync();

    public async Task<string?> FindCustomerNameAsync(string cif)
        => await db.DebtDocuments.Where(d => d.CustomerCif == cif)
               .OrderByDescending(d => d.CreatedAt).Select(d => d.CustomerName).FirstOrDefaultAsync()
           ?? await db.ProgressRecords.Where(x => x.CustomerCif == cif)
               .OrderByDescending(x => x.CreatedAt).Select(x => x.CustomerName).FirstOrDefaultAsync();

    public async Task AddAsync(IEnumerable<ProgressRecord> records)
    {
        db.ProgressRecords.AddRange(records);
        await db.SaveChangesAsync();
    }

    public async Task SaveAsync(ProgressRecord record, ProgressRecordLog log)
    {
        db.ProgressRecordLogs.Add(log);
        await db.SaveChangesAsync();
    }
}
