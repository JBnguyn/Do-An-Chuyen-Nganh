using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoPartsManagement.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dòng cấu hình đã có: mặc định 8:00 - 17:30, Thứ 2 - Thứ 7, bật báo ngoài giờ
            // (AfterHoursMessage để trống thì code dùng câu mặc định)
            migrationBuilder.AddColumn<string>(
                name: "AfterHoursMessage",
                table: "BotSettings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AfterHoursNotice",
                table: "BotSettings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "CloseTime",
                table: "BotSettings",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(17, 30, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "OpenTime",
                table: "BotSettings",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(8, 0, 0));

            migrationBuilder.AddColumn<string>(
                name: "WorkDays",
                table: "BotSettings",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "1,2,3,4,5,6");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AfterHoursMessage",
                table: "BotSettings");

            migrationBuilder.DropColumn(
                name: "AfterHoursNotice",
                table: "BotSettings");

            migrationBuilder.DropColumn(
                name: "CloseTime",
                table: "BotSettings");

            migrationBuilder.DropColumn(
                name: "OpenTime",
                table: "BotSettings");

            migrationBuilder.DropColumn(
                name: "WorkDays",
                table: "BotSettings");
        }
    }
}
