using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class NoticeRead : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ReadAt",
            table: "Notices",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // In place (SQLite 3.35+) instead of EF's table rebuild, which turns foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "Notices" DROP COLUMN "ReadAt";""");
    }
}
