using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddGamesAndMatches : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Members_GroupId",
                table: "Members");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Members_GroupId_Id",
                table: "Members",
                columns: new[] { "GroupId", "Id" });

            migrationBuilder.CreateTable(
                name: "Games",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Games", x => x.Id);
                    table.UniqueConstraint("AK_Games_GroupId_Id", x => new { x.GroupId, x.Id });
                    table.ForeignKey(
                        name: "FK_Games_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Attendances",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendances", x => new { x.GameId, x.MemberId });
                    table.ForeignKey(
                        name: "FK_Attendances_Games_GroupId_GameId",
                        columns: x => new { x.GroupId, x.GameId },
                        principalTable: "Games",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Attendances_Members_GroupId_MemberId",
                        columns: x => new { x.GroupId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Teams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Teams", x => x.Id);
                    table.UniqueConstraint("AK_Teams_GroupId_GameId_Id", x => new { x.GroupId, x.GameId, x.Id });
                    table.ForeignKey(
                        name: "FK_Teams_Games_GroupId_GameId",
                        columns: x => new { x.GroupId, x.GameId },
                        principalTable: "Games",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Matches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    FirstTeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecondTeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Duration = table.Column<TimeSpan>(type: "interval", nullable: true),
                    IsFinished = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Matches", x => x.Id);
                    table.UniqueConstraint("AK_Matches_GroupId_Id", x => new { x.GroupId, x.Id });
                    table.CheckConstraint("CK_Matches_DifferentTeams", "\"FirstTeamId\" <> \"SecondTeamId\"");
                    table.ForeignKey(
                        name: "FK_Matches_Games_GroupId_GameId",
                        columns: x => new { x.GroupId, x.GameId },
                        principalTable: "Games",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Matches_Teams_GroupId_GameId_FirstTeamId",
                        columns: x => new { x.GroupId, x.GameId, x.FirstTeamId },
                        principalTable: "Teams",
                        principalColumns: new[] { "GroupId", "GameId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Matches_Teams_GroupId_GameId_SecondTeamId",
                        columns: x => new { x.GroupId, x.GameId, x.SecondTeamId },
                        principalTable: "Teams",
                        principalColumns: new[] { "GroupId", "GameId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TeamPlayers",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeamPlayers", x => new { x.GameId, x.MemberId });
                    table.ForeignKey(
                        name: "FK_TeamPlayers_Games_GroupId_GameId",
                        columns: x => new { x.GroupId, x.GameId },
                        principalTable: "Games",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TeamPlayers_Members_GroupId_MemberId",
                        columns: x => new { x.GroupId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeamPlayers_Teams_GroupId_GameId_TeamId",
                        columns: x => new { x.GroupId, x.GameId, x.TeamId },
                        principalTable: "Teams",
                        principalColumns: new[] { "GroupId", "GameId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MatchPlayers",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    Side = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchPlayers", x => new { x.MatchId, x.MemberId });
                    table.CheckConstraint("CK_MatchPlayers_Side", "\"Side\" IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_MatchPlayers_Matches_GroupId_MatchId",
                        columns: x => new { x.GroupId, x.MatchId },
                        principalTable: "Matches",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MatchPlayers_Members_GroupId_MemberId",
                        columns: x => new { x.GroupId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Goals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    Elapsed = table.Column<TimeSpan>(type: "interval", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Goals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Goals_MatchPlayers_MatchId_MemberId",
                        columns: x => new { x.MatchId, x.MemberId },
                        principalTable: "MatchPlayers",
                        principalColumns: new[] { "MatchId", "MemberId" });
                    table.ForeignKey(
                        name: "FK_Goals_Matches_GroupId_MatchId",
                        columns: x => new { x.GroupId, x.MatchId },
                        principalTable: "Matches",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_GroupId_GameId",
                table: "Attendances",
                columns: new[] { "GroupId", "GameId" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_GroupId_MemberId",
                table: "Attendances",
                columns: new[] { "GroupId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_Goals_GroupId_MatchId",
                table: "Goals",
                columns: new[] { "GroupId", "MatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_Goals_MatchId_MemberId",
                table: "Goals",
                columns: new[] { "MatchId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_GameId_InProgress",
                table: "Matches",
                column: "GameId",
                unique: true,
                filter: "NOT \"IsFinished\"");

            migrationBuilder.CreateIndex(
                name: "IX_Matches_GameId_Number",
                table: "Matches",
                columns: new[] { "GameId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Matches_GroupId_GameId_FirstTeamId",
                table: "Matches",
                columns: new[] { "GroupId", "GameId", "FirstTeamId" });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_GroupId_GameId_SecondTeamId",
                table: "Matches",
                columns: new[] { "GroupId", "GameId", "SecondTeamId" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchPlayers_GroupId_MatchId",
                table: "MatchPlayers",
                columns: new[] { "GroupId", "MatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchPlayers_GroupId_MemberId",
                table: "MatchPlayers",
                columns: new[] { "GroupId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_TeamPlayers_GroupId_GameId_TeamId",
                table: "TeamPlayers",
                columns: new[] { "GroupId", "GameId", "TeamId" });

            migrationBuilder.CreateIndex(
                name: "IX_TeamPlayers_GroupId_MemberId",
                table: "TeamPlayers",
                columns: new[] { "GroupId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_Teams_GameId_Number",
                table: "Teams",
                columns: new[] { "GameId", "Number" },
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attendances");

            migrationBuilder.DropTable(
                name: "Goals");

            migrationBuilder.DropTable(
                name: "TeamPlayers");

            migrationBuilder.DropTable(
                name: "MatchPlayers");

            migrationBuilder.DropTable(
                name: "Matches");

            migrationBuilder.DropTable(
                name: "Teams");

            migrationBuilder.DropTable(
                name: "Games");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Members_GroupId_Id",
                table: "Members");

            migrationBuilder.CreateIndex(
                name: "IX_Members_GroupId",
                table: "Members",
                column: "GroupId");
        }
    }
}
