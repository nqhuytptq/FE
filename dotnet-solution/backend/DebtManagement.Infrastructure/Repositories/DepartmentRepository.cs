using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Infrastructure.Data;
using DebtManagement.Shared.DTOs;
using Microsoft.EntityFrameworkCore;

namespace DebtManagement.Infrastructure.Repositories;

public class DepartmentRepository : IDepartmentRepository
{
    private readonly AppDbContext _db;

    public DepartmentRepository(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<Department>> GetAllAsync()
    {
        return await _db.Departments
            .AsNoTracking()
            .OrderBy(d => d.SortOrder)
            .ThenBy(d => d.Code)
            .ToListAsync();
    }

    public async Task<Department?> GetByIdAsync(Guid id)
    {
        return await _db.Departments.FindAsync(id);
    }

    public async Task<Department?> GetByCodeAsync(string code)
    {
        var normalized = code.Trim().ToUpper();
        return await _db.Departments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Code.ToUpper() == normalized);
    }

    public async Task<List<DepartmentDto>> GetAllWithStatsAsync(string? keyword = null)
    {
        var query = _db.Departments.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim().ToLower();
            query = query.Where(d =>
                d.Code.ToLower().Contains(kw) ||
                d.Name.ToLower().Contains(kw) ||
                (d.Description != null && d.Description.ToLower().Contains(kw)));
        }

        return await query
            .OrderBy(d => d.SortOrder)
            .ThenBy(d => d.Code)
            .Select(d => new DepartmentDto(
                d.Id,
                d.Name,
                d.Code,
                d.Description,
                d.SortOrder,
                _db.Set<AppUser>().Count(u => u.DepartmentId == d.Id)))
            .ToListAsync();
    }

    public async Task<bool> ExistsByCodeAsync(string code, Guid? excludeId = null)
    {
        var normalized = code.Trim().ToUpper();
        return await _db.Departments.AnyAsync(d =>
            d.Code.ToUpper() == normalized &&
            (!excludeId.HasValue || d.Id != excludeId.Value));
    }

    public async Task<bool> ExistsByNameAsync(string name, Guid? excludeId = null)
    {
        var normalized = name.Trim().ToLower();
        return await _db.Departments.AnyAsync(d =>
            d.Name.ToLower() == normalized &&
            (!excludeId.HasValue || d.Id != excludeId.Value));
    }

    public async Task<string?> GetDeleteBlockerReasonAsync(Guid id)
    {
        var userCount = await _db.Set<AppUser>().CountAsync(u => u.DepartmentId == id);
        if (userCount > 0)
            return $"Không thể xóa vì phòng ban đang có {userCount} tài khoản cán bộ trực thuộc.";

        var hasDocuments = await _db.DebtDocuments.AnyAsync(doc => doc.CurrentDepartmentId == id);
        if (hasDocuments)
            return "Không thể xóa vì phòng ban đang xử lý hồ sơ chứng từ nợ trên hệ thống.";

        return null;
    }

    public async Task<Department> AddAsync(Department department)
    {
        _db.Departments.Add(department);
        await _db.SaveChangesAsync();
        return department;
    }

    public async Task UpdateAsync(Department department)
    {
        _db.Departments.Update(department);
        await _db.SaveChangesAsync();
    }

    public async Task DeleteAsync(Department department)
    {
        _db.Departments.Remove(department);
        await _db.SaveChangesAsync();
    }
}