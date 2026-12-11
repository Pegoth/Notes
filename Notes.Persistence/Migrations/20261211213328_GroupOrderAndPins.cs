using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class GroupOrderAndPins : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "Pinned",
            table: "Notes",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "HiddenFromHome",
            table: "Groups",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "SortKey",
            table: "Groups",
            type: "TEXT",
            maxLength: 256,
            nullable: false,
            defaultValue: "");

        // The existing groups get their keys at startup (GroupKeyBackfill), in alphabetical order: SQLite's NOCASE would sort accented names last
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // In place (SQLite 3.35+) instead of EF's table rebuild, which turns foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "Notes" DROP COLUMN "Pinned";""");
        migrationBuilder.Sql("""ALTER TABLE "Groups" DROP COLUMN "HiddenFromHome";""");
        migrationBuilder.Sql("""ALTER TABLE "Groups" DROP COLUMN "SortKey";""");
    }
}
