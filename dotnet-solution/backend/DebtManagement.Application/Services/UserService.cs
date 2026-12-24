using BCrypt.Net;
using DebtManagement.Shared.DTOs;
using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.Constants;

namespace DebtManagement.Application.Services;

public class UserService(
    IUserRepository userRepo,
    IDepartmentRepository departments,
    IDebtDocumentRepository docs) : IUserService
{
    private async Task EnsureRoleFitsDepartmentAsync(string? role, Guid? departmentId)
    {
        if (role != WorkflowConstants.RolePgdCounter) return;
        var dept = departmentId.HasValue ? await departments.GetByIdAsync(departmentId.Value) : null;
        if (!WorkflowConstants.IsPgdDept(dept?.Code))
            throw new InvalidOperationException("Vai trò Cán bộ tác nghiệp (PGD) chỉ gán được cho tài khoản thuộc PGD.");
    }

    public async Task<string?> GetChangeWarningAsync(Guid id, UpdateUserRequest request)
    {
        var user = await userRepo.GetFreshByIdAsync(id);
        if (user == null) return null;

        var toCounter = request.Role == WorkflowConstants.RolePgdCounter && user.Role != WorkflowConstants.RolePgdCounter;
        var leavesCounter = user.Role == WorkflowConstants.RolePgdCounter
            && (request.Role != WorkflowConstants.RolePgdCounter || request.DepartmentId != user.DepartmentId || !request.IsActive);
        if (!toCounter && !leavesCounter) return null;

        static string List(List<DebtDocument> x)
            => string.Join(", ", x.Take(5).Select(d => d.DocumentNumber)) + (x.Count > 5 ? ", ..." : "");

        var all = await docs.GetAllAsync(null, null, null);
        if (toCounter)
        {
            // Từ bước đủ chứng từ trở đi người tạo không còn việc gì phải làm.
            var open = all.Where(d => d.CreatedByUserId == id && d.Status is not (DocumentStatus.Completed
                or DocumentStatus.PdvPendingTransferPkt or DocumentStatus.PktPendingReceive
                or DocumentStatus.PktReceived or DocumentStatus.PktRejected)).ToList();
            return open.Count == 0 ? null
                : $"{user.Name} còn {open.Count} hồ sơ tự tạo chưa xong ({List(open)}). Sau khi đổi vai trò, cán bộ này không bổ sung chứng từ hay gửi lại được nữa.";
        }

        var held = all.Where(d => WorkflowConstants.IsPgdInternal(d.WorkflowType)
            && d.PdvReceiverId == id && d.Status != DocumentStatus.Completed).ToList();
        return held.Count == 0 ? null
            : $"{user.Name} đang giữ {held.Count} hồ sơ nội bộ PGD chưa xong ({List(held)}). Lãnh đạo PGD cần đổi người tiếp nhận cho các hồ sơ này.";
    }

    private static AppUserDto Map(AppUser u) => AuthService.MapUser(u);

    public async Task<IReadOnlyList<AppUserDto>> GetAllAsync()
        => (await userRepo.GetAllAsync()).Select(Map).ToList();

    public async Task<IReadOnlyList<AppUserDto>> GetActiveAsync()
        => (await userRepo.GetActiveAsync()).Select(Map).ToList();

    public async Task<AppUserDto?> GetByIdAsync(Guid id)
    {
        var u = await userRepo.GetFreshByIdAsync(id);
        return u == null ? null : Map(u);
    }

    public async Task<AppUserDto> CreateAsync(CreateUserRequest request)
    {
        var existing = await userRepo.GetByEmailAsync(request.Email.Trim().ToLower());
        if (existing != null) throw new InvalidOperationException("Email đã tồn tại");
        await EnsureRoleFitsDepartmentAsync(request.Role, request.DepartmentId);

        var passwordHash = string.IsNullOrWhiteSpace(request.Password)
            ? "AD_AUTH_ONLY"
            : BCrypt.Net.BCrypt.HashPassword(request.Password);

        var user = new AppUser
        {
            Name = request.Name.Trim(),
            Email = request.Email.Trim().ToLower(),
            PasswordHash = passwordHash,
            Role = request.Role,
            DepartmentId = request.DepartmentId,
            IsActive = true,
        };
        await userRepo.AddAsync(user);
        return Map((await userRepo.GetByIdAsync(user.Id))!);
    }

    public async Task<AppUserDto> UpdateAsync(Guid id, UpdateUserRequest request)
    {
        var user = await userRepo.GetForUpdateAsync(id)
            ?? throw new InvalidOperationException("Người dùng không tồn tại");
        await EnsureRoleFitsDepartmentAsync(request.Role, request.DepartmentId);
        user.Name = request.Name.Trim();
        user.Role = request.Role;
        user.DepartmentId = request.DepartmentId;
        user.IsActive = request.IsActive;
        if (!string.IsNullOrWhiteSpace(request.Password))
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
        await userRepo.UpdateAsync(user);
        return Map((await userRepo.GetByIdAsync(user.Id))!);
    }
}