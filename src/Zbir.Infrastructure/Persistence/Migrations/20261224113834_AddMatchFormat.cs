using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddMatchFormat : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Format_GoalLimit",
                table: "Matches",
                type: "integer",
                nullable: true,
                defaultValue: 2);

            migrationBuilder.AddColumn<int>(
                name: "Format_Minutes",
                table: "Matches",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<int>(
                name: "Format_PlayersOnField",
                table: "Matches",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<bool>(
                name: "MustHaveWinner",
                table: "Matches",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Format_GoalLimit",
                table: "Groups",
                type: "integer",
                nullable: true,
                defaultValue: 2);

            migrationBuilder.AddColumn<int>(
                name: "Format_Minutes",
                table: "Groups",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<int>(
                name: "Format_PlayersOnField",
                table: "Groups",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "TeamCount",
                table: "Groups",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<int>(
                name: "Format_GoalLimit",
                table: "Games",
                type: "integer",
                nullable: true,
                defaultValue: 2);

            migrationBuilder.AddColumn<int>(
                name: "Format_Minutes",
                table: "Games",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<int>(
                name: "Format_PlayersOnField",
                table: "Games",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<bool>(
                name: "HasOwnFormat",
                table: "Games",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""UPDATE "Matches" SET "MustHaveWinner" = TRUE WHERE "Number" = 1""");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Matches_Format",
                table: "Matches",
                sql: "\"Format_Minutes\" BETWEEN 1 AND 120 AND \"Format_GoalLimit\" BETWEEN 1 AND 20 AND \"Format_PlayersOnField\" BETWEEN 1 AND 11");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Groups_Format",
                table: "Groups",
                sql: "\"Format_Minutes\" BETWEEN 1 AND 120 AND \"Format_GoalLimit\" BETWEEN 1 AND 20 AND \"Format_PlayersOnField\" BETWEEN 1 AND 11");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Groups_TeamCount",
                table: "Groups",
                sql: "\"TeamCount\" BETWEEN 2 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Games_Format",
                table: "Games",
                sql: "\"Format_Minutes\" BETWEEN 1 AND 120 AND \"Format_GoalLimit\" BETWEEN 1 AND 20 AND \"Format_PlayersOnField\" BETWEEN 1 AND 11");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Matches_Format",
                table: "Matches");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Groups_Format",
                table: "Groups");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Groups_TeamCount",
                table: "Groups");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Games_Format",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "Format_GoalLimit",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "Format_Minutes",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "Format_PlayersOnField",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "MustHaveWinner",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "Format_GoalLimit",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "Format_Minutes",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "Format_PlayersOnField",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "TeamCount",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "Format_GoalLimit",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "Format_Minutes",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "Format_PlayersOnField",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "HasOwnFormat",
                table: "Games");
        }
    }
}
