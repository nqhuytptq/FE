using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DebtManagement.Infrastructure.Repositories;

public class SystemSettingRepository(AppDbContext db) : ISystemSettingRepository
{
    public Task<SystemSetting?> GetByKeyAsync(string key)
        => db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key);

    public async Task UpsertAsync(SystemSetting setting)
    {
        db.ChangeTracker.Clear();
        var existing = await db.SystemSettings.FirstOrDefaultAsync(x => x.Key == setting.Key);
        if (existing == null)
        {
            db.SystemSettings.Add(setting);
        }
        else
        {
            existing.Value = setting.Value;
            existing.Description = setting.Description;
            existing.UpdatedAt = setting.UpdatedAt;
            existing.UpdatedByUserName = setting.UpdatedByUserName;
        }

        await db.SaveChangesAsync();
    }
}