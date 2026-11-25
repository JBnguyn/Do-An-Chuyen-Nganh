using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoPartsManagement.Data.Migrations
{
    /// <summary>
    /// Đổi tên cửa hàng 3H AUTO thành H AUTO: tên bot đã lưu chỉ đổi nếu vẫn là tên mặc định cũ
    /// (Admin đã tự đặt tên khác thì giữ nguyên).
    /// </summary>
    public partial class RenameShopToHAuto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE BotSettings SET BotName = N'Trợ lý H AUTO' WHERE BotName = N'Trợ lý 3H AUTO';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE BotSettings SET BotName = N'Trợ lý 3H AUTO' WHERE BotName = N'Trợ lý H AUTO';");
        }
    }
}
