using System.ComponentModel.DataAnnotations;

namespace DebtManagement.Shared.DTOs;

public class SaveDepartmentRequest
{
    [Required(ErrorMessage = "Vui lòng nhập mã phòng ban.")]
    [MaxLength(30, ErrorMessage = "Mã phòng ban tối đa 30 ký tự.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên phòng ban.")]
    [MaxLength(150, ErrorMessage = "Tên phòng ban tối đa 150 ký tự.")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500, ErrorMessage = "Mô tả tối đa 500 ký tự.")]
    public string? Description { get; set; }

    public int SortOrder { get; set; } = 0;
}