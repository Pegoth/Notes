using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class TwoFactor : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TwoFactors",
            columns: table => new
            {
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                Secret = table.Column<byte[]>(type: "BLOB", maxLength: 20, nullable: false),
                LastStep = table.Column<long>(type: "INTEGER", nullable: false),
                EnabledAt = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TwoFactors", x => x.UserId);
                table.ForeignKey(
                    name: "FK_TwoFactors_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RecoveryCodes",
            columns: table => new
            {
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                CodeHash = table.Column<byte[]>(type: "BLOB", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecoveryCodes", x => new { x.UserId, x.CodeHash });
                table.ForeignKey(
                    name: "FK_RecoveryCodes_TwoFactors_UserId",
                    column: x => x.UserId,
                    principalTable: "TwoFactors",
                    principalColumn: "UserId",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RecoveryCodes");

        migrationBuilder.DropTable(
            name: "TwoFactors");
    }
}
