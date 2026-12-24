using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddSubstitutionsAndPauses : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "StartsOnBench",
                table: "MatchPlayers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PausedAt",
                table: "Matches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "PausedTime",
                table: "Matches",
                type: "interval",
                nullable: false,
                defaultValue: new TimeSpan(0, 0, 0, 0, 0));

            migrationBuilder.CreateTable(
                name: "Substitutions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    OutMemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    InMemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    Elapsed = table.Column<TimeSpan>(type: "interval", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Substitutions", x => x.Id);
                    table.CheckConstraint("CK_Substitutions_DifferentPlayers", "\"OutMemberId\" <> \"InMemberId\"");
                    table.ForeignKey(
                        name: "FK_Substitutions_MatchPlayers_MatchId_InMemberId",
                        columns: x => new { x.MatchId, x.InMemberId },
                        principalTable: "MatchPlayers",
                        principalColumns: new[] { "MatchId", "MemberId" });
                    table.ForeignKey(
                        name: "FK_Substitutions_MatchPlayers_MatchId_OutMemberId",
                        columns: x => new { x.MatchId, x.OutMemberId },
                        principalTable: "MatchPlayers",
                        principalColumns: new[] { "MatchId", "MemberId" });
                    table.ForeignKey(
                        name: "FK_Substitutions_Matches_GroupId_MatchId",
                        columns: x => new { x.GroupId, x.MatchId },
                        principalTable: "Matches",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Substitutions_GroupId_MatchId",
                table: "Substitutions",
                columns: new[] { "GroupId", "MatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_Substitutions_MatchId_Elapsed",
                table: "Substitutions",
                columns: new[] { "MatchId", "Elapsed" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Substitutions_MatchId_InMemberId",
                table: "Substitutions",
                columns: new[] { "MatchId", "InMemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_Substitutions_MatchId_OutMemberId",
                table: "Substitutions",
                columns: new[] { "MatchId", "OutMemberId" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Substitutions");

            migrationBuilder.DropColumn(
                name: "StartsOnBench",
                table: "MatchPlayers");

            migrationBuilder.DropColumn(
                name: "PausedAt",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "PausedTime",
                table: "Matches");
        }
    }
}
