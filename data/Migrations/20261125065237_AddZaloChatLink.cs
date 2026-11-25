using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoPartsManagement.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddZaloChatLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChatLink",
                table: "ZaloBotConnections",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChatLink",
                table: "ZaloBotConnections");
        }
    }
}
