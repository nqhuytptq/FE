using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DebtManagement.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class DepartmentsController : ControllerBase
{
    private readonly IDepartmentRepository _departmentRepo;

    public DepartmentsController(IDepartmentRepository departmentRepo)
    {
        _departmentRepo = departmentRepo;
    }

    // GET: api/departments?keyword=
    [HttpGet]
    public async Task<ActionResult<List<DepartmentDto>>> GetAll([FromQuery] string? keyword)
    {
        var list = await _departmentRepo.GetAllWithStatsAsync(keyword);
        return Ok(list);
    }

    // POST: api/departments
    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<DepartmentDto>> Create([FromBody] SaveDepartmentRequest request)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        var name = request.Name.Trim();

        if (await _departmentRepo.ExistsByCodeAsync(code))
            return BadRequest(new { message = $"Mã phòng ban '{code}' đã tồn tại." });

        if (await _departmentRepo.ExistsByNameAsync(name))
            return BadRequest(new { message = $"Tên phòng ban '{name}' đã tồn tại." });

        var entity = await _departmentRepo.AddAsync(new Department
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = name,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            SortOrder = request.SortOrder
        });

        return Ok(new DepartmentDto(entity.Id, entity.Name, entity.Code, entity.Description, entity.SortOrder, 0));
    }

    // PUT: api/departments/{id}
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<DepartmentDto>> Update(Guid id, [FromBody] SaveDepartmentRequest request)
    {
        var entity = await _departmentRepo.GetByIdAsync(id);
        if (entity == null)
            return NotFound(new { message = "Không tìm thấy phòng ban cần cập nhật." });

        var code = request.Code.Trim().ToUpperInvariant();
        var name = request.Name.Trim();

        if (await _departmentRepo.ExistsByCodeAsync(code, id))
            return BadRequest(new { message = $"Mã phòng ban '{code}' đã được sử dụng cho phòng ban khác." });

        if (await _departmentRepo.ExistsByNameAsync(name, id))
            return BadRequest(new { message = $"Tên phòng ban '{name}' đã được sử dụng cho phòng ban khác." });

        entity.Code = code;
        entity.Name = name;
        entity.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        entity.SortOrder = request.SortOrder;

        await _departmentRepo.UpdateAsync(entity);

        return Ok(new DepartmentDto(entity.Id, entity.Name, entity.Code, entity.Description, entity.SortOrder, 0));
    }

    // DELETE: api/departments/{id}
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var entity = await _departmentRepo.GetByIdAsync(id);
        if (entity == null)
            return NotFound(new { message = "Phòng ban không tồn tại hoặc đã bị xóa." });

        var blockerReason = await _departmentRepo.GetDeleteBlockerReasonAsync(id);
        if (!string.IsNullOrEmpty(blockerReason))
            return BadRequest(new { message = blockerReason });

        try
        {
            await _departmentRepo.DeleteAsync(entity);
            return NoContent();
        }
        catch (DbUpdateException)
        {
            return BadRequest(new { message = "Không thể xóa phòng ban vì đang được tham chiếu trong lịch sử luân chuyển hoặc chứng từ nợ." });
        }
    }
}