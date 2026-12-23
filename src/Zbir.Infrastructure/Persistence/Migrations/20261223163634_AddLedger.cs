using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zbir.Infrastructure.Persistence.Migrations
{
    public partial class AddLedger : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LedgerEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    AmountKopecks = table.Column<long>(type: "bigint", nullable: false),
                    ReversedEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedgerEntries", x => x.Id);
                    table.UniqueConstraint("AK_LedgerEntries_GroupId_MemberId_Id", x => new { x.GroupId, x.MemberId, x.Id });
                    table.CheckConstraint("CK_LedgerEntries_Amount", "(\"Kind\" = 1 AND \"AmountKopecks\" < 0 AND \"ReversedEntryId\" IS NULL) OR (\"Kind\" = 2 AND \"AmountKopecks\" > 0 AND \"ReversedEntryId\" IS NULL) OR (\"Kind\" = 3 AND \"AmountKopecks\" <> 0 AND \"ReversedEntryId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_LedgerEntries_LedgerEntries_GroupId_MemberId_ReversedEntryId",
                        columns: x => new { x.GroupId, x.MemberId, x.ReversedEntryId },
                        principalTable: "LedgerEntries",
                        principalColumns: new[] { "GroupId", "MemberId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LedgerEntries_Members_GroupId_MemberId",
                        columns: x => new { x.GroupId, x.MemberId },
                        principalTable: "Members",
                        principalColumns: new[] { "GroupId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_GroupId_MemberId_ReversedEntryId",
                table: "LedgerEntries",
                columns: new[] { "GroupId", "MemberId", "ReversedEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_ReversedEntryId",
                table: "LedgerEntries",
                column: "ReversedEntryId",
                unique: true);

            migrationBuilder.Sql(
                """
                CREATE FUNCTION reject_ledger_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Ledger entries are immutable' USING ERRCODE = 'restrict_violation';
                END;
                $$;

                CREATE TRIGGER ledger_entries_immutable
                BEFORE UPDATE OR DELETE OR TRUNCATE ON "LedgerEntries"
                FOR EACH STATEMENT EXECUTE FUNCTION reject_ledger_change();
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LedgerEntries");

            migrationBuilder.Sql("DROP FUNCTION reject_ledger_change();");
        }
    }
}
