using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddJoinNameConfirmation : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "NameConfirmationId",
                table: "JoinRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_JoinRequests_NameConfirmationId",
                table: "JoinRequests",
                column: "NameConfirmationId",
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JoinRequests_NameConfirmationId",
                table: "JoinRequests");

            migrationBuilder.DropColumn(
                name: "NameConfirmationId",
                table: "JoinRequests");
        }
    }
}
