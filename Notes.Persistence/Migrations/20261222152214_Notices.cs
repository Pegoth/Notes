using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class Notices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DeviceKnownSince",
            table: "Sessions",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EraseRequestedAt",
            table: "Sessions",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Notices",
            columns: table => new
            {
                Id = table.Column<uint>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                DeviceName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                UserAgent = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                IpAddress = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<string>(type: "TEXT", nullable: false),
                RejectedAt = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Notices", x => x.Id);
                table.ForeignKey(
                    name: "FK_Notices_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Notices_UserId",
            table: "Notices",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Notices");

        // In place (SQLite 3.35+) instead of EF's table rebuild, which turns foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "Sessions" DROP COLUMN "DeviceKnownSince";""");
        migrationBuilder.Sql("""ALTER TABLE "Sessions" DROP COLUMN "EraseRequestedAt";""");
    }
}
