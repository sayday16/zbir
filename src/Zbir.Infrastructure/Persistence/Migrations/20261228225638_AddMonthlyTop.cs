using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddMonthlyTop : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "StatisticsMonth",
                table: "OutboxMessages",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_GroupId_StatisticsMonth",
                table: "OutboxMessages",
                columns: new[] { "GroupId", "StatisticsMonth" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_OutboxMessages_MonthlyTop",
                table: "OutboxMessages",
                sql: "(\"Kind\" = 8) = (\"StatisticsMonth\" IS NOT NULL)");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_GroupId_StatisticsMonth",
                table: "OutboxMessages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OutboxMessages_MonthlyTop",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "StatisticsMonth",
                table: "OutboxMessages");
        }
    }
}
