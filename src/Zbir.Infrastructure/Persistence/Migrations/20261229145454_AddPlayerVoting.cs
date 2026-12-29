using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddPlayerVoting : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "OutboxMessages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlayerVotes",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoterId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: false),
                    VotedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerVotes", x => new { x.GameId, x.VoterId });
                    table.CheckConstraint("CK_PlayerVotes_NotSelf", "\"VoterId\" <> \"CandidateId\"");
                    table.ForeignKey(
                        name: "FK_PlayerVotes_Games_GroupId_GameId",
                        columns: x => new { x.GroupId, x.GameId },
                        principalTable: "Games",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PlayerVotes_Members_GroupId_CandidateId",
                        columns: x => new { x.GroupId, x.CandidateId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlayerVotes_Members_GroupId_VoterId",
                        columns: x => new { x.GroupId, x.VoterId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_GroupId_GameId_Kind",
                table: "OutboxMessages",
                columns: new[] { "GroupId", "GameId", "Kind" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_OutboxMessages_Voting",
                table: "OutboxMessages",
                sql: "(\"Kind\" IN (9, 10)) = (\"GameId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerVotes_GroupId_CandidateId",
                table: "PlayerVotes",
                columns: new[] { "GroupId", "CandidateId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerVotes_GroupId_GameId",
                table: "PlayerVotes",
                columns: new[] { "GroupId", "GameId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerVotes_GroupId_VoterId",
                table: "PlayerVotes",
                columns: new[] { "GroupId", "VoterId" });

            migrationBuilder.AddForeignKey(
                name: "FK_OutboxMessages_Games_GroupId_GameId",
                table: "OutboxMessages",
                columns: new[] { "GroupId", "GameId" },
                principalTable: "Games",
                principalColumns: new[] { "GroupId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OutboxMessages_Games_GroupId_GameId",
                table: "OutboxMessages");

            migrationBuilder.DropTable(
                name: "PlayerVotes");

            migrationBuilder.DropIndex(
                name: "IX_OutboxMessages_GroupId_GameId_Kind",
                table: "OutboxMessages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OutboxMessages_Voting",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "OutboxMessages");
        }
    }
}
