using DebtManagement.Domain.Entities;

namespace DebtManagement.Application.Interfaces;

public interface ISystemSettingRepository
{
    Task<SystemSetting?> GetByKeyAsync(string key);
    Task UpsertAsync(SystemSetting setting);
}