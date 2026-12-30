using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddHandledUpdates : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HandledUpdates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    HandledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HandledUpdates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HandledUpdates_HandledAt",
                table: "HandledUpdates",
                column: "HandledAt");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HandledUpdates");
        }
    }
}
