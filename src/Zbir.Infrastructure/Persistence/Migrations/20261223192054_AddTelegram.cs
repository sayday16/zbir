using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddTelegram : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "TelegramUserId",
                table: "Members",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConnectionCode",
                table: "Groups",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConnectionCodeExpiresAt",
                table: "Groups",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OrganizerTelegramId",
                table: "Groups",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TelegramChatId",
                table: "Groups",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GamePolls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    TelegramPollId = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GamePolls", x => x.Id);
                    table.UniqueConstraint("AK_GamePolls_GroupId_Id", x => new { x.GroupId, x.Id });
                    table.ForeignKey(
                        name: "FK_GamePolls_Games_GroupId_GameId",
                        columns: x => new { x.GroupId, x.GameId },
                        principalTable: "Games",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JoinRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    TelegramUserId = table.Column<long>(type: "bigint", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FullName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JoinRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JoinRequests_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PollSchedules",
                columns: table => new
                {
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    PollDay = table.Column<int>(type: "integer", nullable: false),
                    PollTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    GameDay = table.Column<int>(type: "integer", nullable: false),
                    GameTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PollSchedules", x => x.GroupId);
                    table.ForeignKey(
                        name: "FK_PollSchedules_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PollVotes",
                columns: table => new
                {
                    GamePollId = table.Column<Guid>(type: "uuid", nullable: false),
                    TelegramUserId = table.Column<long>(type: "bigint", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    WillCome = table.Column<bool>(type: "boolean", nullable: false),
                    VotedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PollVotes", x => new { x.GamePollId, x.TelegramUserId });
                    table.ForeignKey(
                        name: "FK_PollVotes_GamePolls_GroupId_GamePollId",
                        columns: x => new { x.GroupId, x.GamePollId },
                        principalTable: "GamePolls",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Members_GroupId_TelegramUserId",
                table: "Members",
                columns: new[] { "GroupId", "TelegramUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Groups_ConnectionCode",
                table: "Groups",
                column: "ConnectionCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Groups_TelegramChatId",
                table: "Groups",
                column: "TelegramChatId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GamePolls_GroupId_GameId",
                table: "GamePolls",
                columns: new[] { "GroupId", "GameId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GamePolls_TelegramPollId",
                table: "GamePolls",
                column: "TelegramPollId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JoinRequests_GroupId_TelegramUserId",
                table: "JoinRequests",
                columns: new[] { "GroupId", "TelegramUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PollVotes_GroupId_GamePollId",
                table: "PollVotes",
                columns: new[] { "GroupId", "GamePollId" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JoinRequests");

            migrationBuilder.DropTable(
                name: "PollSchedules");

            migrationBuilder.DropTable(
                name: "PollVotes");

            migrationBuilder.DropTable(
                name: "GamePolls");

            migrationBuilder.DropIndex(
                name: "IX_Members_GroupId_TelegramUserId",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Groups_ConnectionCode",
                table: "Groups");

            migrationBuilder.DropIndex(
                name: "IX_Groups_TelegramChatId",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "TelegramUserId",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "ConnectionCode",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "ConnectionCodeExpiresAt",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "OrganizerTelegramId",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "TelegramChatId",
                table: "Groups");
        }
    }
}
