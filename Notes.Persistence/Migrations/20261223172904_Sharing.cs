using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class Sharing : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AuthorName",
            table: "Versions",
            type: "TEXT",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "NoteId",
            table: "Notices",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NoteTitle",
            table: "Notices",
            type: "TEXT",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "UserName",
            table: "Notices",
            type: "TEXT",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "IgnoredUsers",
            columns: table => new
            {
                Id = table.Column<uint>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                IgnoredUserId = table.Column<uint>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IgnoredUsers", x => x.Id);
                table.ForeignKey(
                    name: "FK_IgnoredUsers_Users_IgnoredUserId",
                    column: x => x.IgnoredUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_IgnoredUsers_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ShareLinks",
            columns: table => new
            {
                Id = table.Column<uint>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                NoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                Token = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                IsPublic = table.Column<bool>(type: "INTEGER", nullable: false),
                CanEdit = table.Column<bool>(type: "INTEGER", nullable: false),
                SingleUse = table.Column<bool>(type: "INTEGER", nullable: false),
                DeviceTime = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                ExpiresAt = table.Column<string>(type: "TEXT", nullable: true),
                OpenCount = table.Column<int>(type: "INTEGER", nullable: false),
                LastOpenedAt = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShareLinks", x => x.Id);
                table.ForeignKey(
                    name: "FK_ShareLinks_Notes_NoteId",
                    column: x => x.NoteId,
                    principalTable: "Notes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Shares",
            columns: table => new
            {
                Id = table.Column<uint>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                NoteId = table.Column<Guid>(type: "TEXT", nullable: true),
                OwnerId = table.Column<uint>(type: "INTEGER", nullable: true),
                OwnerName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                RecipientId = table.Column<uint>(type: "INTEGER", nullable: true),
                RecipientName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                RecipientNoteId = table.Column<Guid>(type: "TEXT", nullable: true),
                CanEdit = table.Column<bool>(type: "INTEGER", nullable: false),
                State = table.Column<int>(type: "INTEGER", nullable: false),
                EndReason = table.Column<int>(type: "INTEGER", nullable: true),
                DeviceTime = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                ExpiresAt = table.Column<string>(type: "TEXT", nullable: true),
                AcceptedAt = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Shares", x => x.Id);
                table.ForeignKey(
                    name: "FK_Shares_Notes_NoteId",
                    column: x => x.NoteId,
                    principalTable: "Notes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Shares_Notes_RecipientNoteId",
                    column: x => x.RecipientNoteId,
                    principalTable: "Notes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Shares_Users_OwnerId",
                    column: x => x.OwnerId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Shares_Users_RecipientId",
                    column: x => x.RecipientId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        // In place, with their foreign keys: EF would rebuild the tables for them, with foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "Versions" ADD COLUMN "AuthorId" INTEGER NULL REFERENCES "Users" ("Id") ON DELETE SET NULL;""");
        migrationBuilder.Sql("""ALTER TABLE "Notices" ADD COLUMN "ShareId" INTEGER NULL REFERENCES "Shares" ("Id") ON DELETE CASCADE;""");

        migrationBuilder.CreateIndex(
            name: "IX_Versions_AuthorId",
            table: "Versions",
            column: "AuthorId");

        migrationBuilder.CreateIndex(
            name: "IX_Notices_ShareId",
            table: "Notices",
            column: "ShareId");

        migrationBuilder.CreateIndex(
            name: "IX_IgnoredUsers_IgnoredUserId",
            table: "IgnoredUsers",
            column: "IgnoredUserId");

        migrationBuilder.CreateIndex(
            name: "IX_IgnoredUsers_UserId_IgnoredUserId",
            table: "IgnoredUsers",
            columns: new[] { "UserId", "IgnoredUserId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ShareLinks_NoteId",
            table: "ShareLinks",
            column: "NoteId");

        migrationBuilder.CreateIndex(
            name: "IX_ShareLinks_Token",
            table: "ShareLinks",
            column: "Token",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Shares_NoteId",
            table: "Shares",
            column: "NoteId");

        migrationBuilder.CreateIndex(
            name: "IX_Shares_OwnerId",
            table: "Shares",
            column: "OwnerId");

        migrationBuilder.CreateIndex(
            name: "IX_Shares_RecipientId",
            table: "Shares",
            column: "RecipientId");

        migrationBuilder.CreateIndex(
            name: "IX_Shares_RecipientNoteId",
            table: "Shares",
            column: "RecipientNoteId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Versions_AuthorId",
            table: "Versions");

        migrationBuilder.DropIndex(
            name: "IX_Notices_ShareId",
            table: "Notices");

        // In place (SQLite 3.35+) instead of EF's table rebuild, which turns foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "Versions" DROP COLUMN "AuthorId";""");
        migrationBuilder.Sql("""ALTER TABLE "Versions" DROP COLUMN "AuthorName";""");
        migrationBuilder.Sql("""ALTER TABLE "Notices" DROP COLUMN "ShareId";""");
        migrationBuilder.Sql("""ALTER TABLE "Notices" DROP COLUMN "NoteId";""");
        migrationBuilder.Sql("""ALTER TABLE "Notices" DROP COLUMN "UserName";""");
        migrationBuilder.Sql("""ALTER TABLE "Notices" DROP COLUMN "NoteTitle";""");

        // Notices of kinds that the older version doesn't know
        migrationBuilder.Sql("""DELETE FROM "Notices" WHERE "Kind" > 2;""");

        migrationBuilder.DropTable(
            name: "IgnoredUsers");

        migrationBuilder.DropTable(
            name: "ShareLinks");

        migrationBuilder.DropTable(
            name: "Shares");
    }
}
