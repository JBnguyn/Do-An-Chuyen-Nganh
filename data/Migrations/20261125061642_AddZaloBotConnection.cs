using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoPartsManagement.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddZaloBotConnection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ZaloBotConnections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BotTokenProtected = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    WebhookSecretProtected = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublicBaseUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    BotId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    BotName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    WebhookRegisteredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConnectedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ZaloBotConnections", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ZaloBotConnections");
        }
    }
}
