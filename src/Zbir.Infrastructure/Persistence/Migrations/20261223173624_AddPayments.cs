using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddPayments : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BankTransactionId",
                table: "LedgerEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "LedgerEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CreditsFullNameMatch",
                table: "Groups",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<long>(
                name: "GamePriceKopecks",
                table: "Groups",
                type: "bigint",
                nullable: false,
                defaultValue: 2000L);

            migrationBuilder.CreateTable(
                name: "BankTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalId = table.Column<string>(type: "text", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AmountKopecks = table.Column<long>(type: "bigint", nullable: false),
                    CurrencyCode = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Comment = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankTransactions", x => x.Id);
                    table.UniqueConstraint("AK_BankTransactions_GroupId_Id", x => new { x.GroupId, x.Id });
                    table.CheckConstraint("CK_BankTransactions_Status", "\"Status\" IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_BankTransactions_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JarConnections",
                columns: table => new
                {
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    JarId = table.Column<string>(type: "text", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    CountsFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ImportedThrough = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JarConnections", x => x.GroupId);
                    table.ForeignKey(
                        name: "FK_JarConnections_Members_GroupId_OwnerId",
                        columns: x => new { x.GroupId, x.OwnerId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PayerAliases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    Signature = table.Column<string>(type: "text", nullable: false),
                    BankTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayerAliases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PayerAliases_BankTransactions_GroupId_BankTransactionId",
                        columns: x => new { x.GroupId, x.BankTransactionId },
                        principalTable: "BankTransactions",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayerAliases_Members_GroupId_MemberId",
                        columns: x => new { x.GroupId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_GroupId_BankTransactionId",
                table: "LedgerEntries",
                columns: new[] { "GroupId", "BankTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_GroupId_GameId",
                table: "LedgerEntries",
                columns: new[] { "GroupId", "GameId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_LedgerEntries_Source",
                table: "LedgerEntries",
                sql: "(\"Kind\" <> 1 OR \"BankTransactionId\" IS NULL) AND (\"Kind\" <> 2 OR \"GameId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Groups_GamePrice",
                table: "Groups",
                sql: "\"GamePriceKopecks\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_ExternalId",
                table: "BankTransactions",
                column: "ExternalId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_GroupId_Status",
                table: "BankTransactions",
                columns: new[] { "GroupId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_JarConnections_GroupId_OwnerId",
                table: "JarConnections",
                columns: new[] { "GroupId", "OwnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_JarConnections_JarId",
                table: "JarConnections",
                column: "JarId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PayerAliases_GroupId_BankTransactionId",
                table: "PayerAliases",
                columns: new[] { "GroupId", "BankTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayerAliases_GroupId_MemberId",
                table: "PayerAliases",
                columns: new[] { "GroupId", "MemberId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayerAliases_GroupId_Signature_MemberId",
                table: "PayerAliases",
                columns: new[] { "GroupId", "Signature", "MemberId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_LedgerEntries_BankTransactions_GroupId_BankTransactionId",
                table: "LedgerEntries",
                columns: new[] { "GroupId", "BankTransactionId" },
                principalTable: "BankTransactions",
                principalColumns: new[] { "GroupId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LedgerEntries_Games_GroupId_GameId",
                table: "LedgerEntries",
                columns: new[] { "GroupId", "GameId" },
                principalTable: "Games",
                principalColumns: new[] { "GroupId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION check_ledger_source() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."BankTransactionId" IS NOT NULL THEN
                        PERFORM 1 FROM "BankTransactions" WHERE "Id" = NEW."BankTransactionId" FOR NO KEY UPDATE;

                        IF (SELECT SUM("AmountKopecks") FROM "LedgerEntries"
                            WHERE "GroupId" = NEW."GroupId" AND "BankTransactionId" = NEW."BankTransactionId")
                            > (SELECT "AmountKopecks" FROM "BankTransactions" WHERE "Id" = NEW."BankTransactionId")
                        THEN
                            RAISE EXCEPTION 'Bank transaction is credited more than once' USING ERRCODE = 'check_violation';
                        END IF;
                    END IF;

                    IF NEW."GameId" IS NOT NULL THEN
                        PERFORM 1 FROM "Games" WHERE "Id" = NEW."GameId" FOR NO KEY UPDATE;

                        IF (SELECT COUNT(*) FILTER (WHERE "Kind" = 1) - COUNT(*) FILTER (WHERE "Kind" = 3)
                            FROM "LedgerEntries"
                            WHERE "GroupId" = NEW."GroupId" AND "GameId" = NEW."GameId" AND "MemberId" = NEW."MemberId") > 1
                        THEN
                            RAISE EXCEPTION 'Game is charged more than once' USING ERRCODE = 'check_violation';
                        END IF;
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE CONSTRAINT TRIGGER ledger_entries_source
                AFTER INSERT ON "LedgerEntries"
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION check_ledger_source();
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP TRIGGER ledger_entries_source ON "LedgerEntries";
                DROP FUNCTION check_ledger_source();
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_LedgerEntries_BankTransactions_GroupId_BankTransactionId",
                table: "LedgerEntries");

            migrationBuilder.DropForeignKey(
                name: "FK_LedgerEntries_Games_GroupId_GameId",
                table: "LedgerEntries");

            migrationBuilder.DropTable(
                name: "JarConnections");

            migrationBuilder.DropTable(
                name: "PayerAliases");

            migrationBuilder.DropTable(
                name: "BankTransactions");

            migrationBuilder.DropIndex(
                name: "IX_LedgerEntries_GroupId_BankTransactionId",
                table: "LedgerEntries");

            migrationBuilder.DropIndex(
                name: "IX_LedgerEntries_GroupId_GameId",
                table: "LedgerEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LedgerEntries_Source",
                table: "LedgerEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Groups_GamePrice",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "BankTransactionId",
                table: "LedgerEntries");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "LedgerEntries");

            migrationBuilder.DropColumn(
                name: "CreditsFullNameMatch",
                table: "Groups");

            migrationBuilder.DropColumn(
                name: "GamePriceKopecks",
                table: "Groups");
        }
    }
}
