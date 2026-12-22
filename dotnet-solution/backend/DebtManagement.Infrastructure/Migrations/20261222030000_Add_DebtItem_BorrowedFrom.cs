using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DebtManagement.Infrastructure.Migrations
{
    /// <summary>
    /// Chỉ thêm cột liên kết chứng từ mượn. Cố ý KHÔNG có UpdateData cho app_users:
    /// seed băm mật khẩu ngẫu nhiên nên "dotnet ef migrations add" luôn sinh lệnh đặt lại mật khẩu mẫu.
    /// </summary>
    public partial class Add_DebtItem_BorrowedFrom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "borrowed_from_item_id",
                table: "debt_items",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "borrowed_from_item_id",
                table: "debt_items");
        }
    }
}
