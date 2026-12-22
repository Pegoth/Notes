using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class Passkeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "PasskeysSkipCode",
            table: "TwoFactors",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "Passkeys",
            columns: table => new
            {
                Id = table.Column<uint>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                CredentialId = table.Column<byte[]>(type: "BLOB", maxLength: 1023, nullable: false),
                PublicKey = table.Column<byte[]>(type: "BLOB", nullable: false),
                SignCount = table.Column<uint>(type: "INTEGER", nullable: false),
                Transports = table.Column<string>(type: "TEXT", nullable: false),
                IsBackupEligible = table.Column<bool>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                LastUsedAt = table.Column<string>(type: "TEXT", nullable: true),
                DeviceTime = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Passkeys", x => x.Id);
                table.ForeignKey(
                    name: "FK_Passkeys_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Passkeys_CredentialId",
            table: "Passkeys",
            column: "CredentialId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Passkeys_UserId",
            table: "Passkeys",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Passkeys");

        // In place (SQLite 3.35+) instead of EF's table rebuild, which turns foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "TwoFactors" DROP COLUMN "PasskeysSkipCode";""");
    }
}
