using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class NoticeConnections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<uint>(
            name: "ConnectionId",
            table: "Notices",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ConnectionName",
            table: "Notices",
            type: "TEXT",
            maxLength: 100,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // In place (SQLite 3.35+) instead of EF's table rebuild, which turns foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "Notices" DROP COLUMN "ConnectionId";""");
        migrationBuilder.Sql("""ALTER TABLE "Notices" DROP COLUMN "ConnectionName";""");

        // Notices of a kind that the older version doesn't know
        migrationBuilder.Sql("""DELETE FROM "Notices" WHERE "Kind" > 8;""");
    }
}
