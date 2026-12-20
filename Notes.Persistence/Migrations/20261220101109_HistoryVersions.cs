using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class HistoryVersions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // NoteVersions stays: HistoryConversion moves its rows at the next start, then drops it

        migrationBuilder.CreateTable(
            name: "Versions",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false),
                SessionId = table.Column<uint>(type: "INTEGER", nullable: true),
                SessionKind = table.Column<int>(type: "INTEGER", nullable: true),
                DeviceName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                UserAgent = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<string>(type: "TEXT", nullable: false),
                NoteCount = table.Column<int>(type: "INTEGER", nullable: false),
                GroupCount = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Versions", x => x.Id);
                table.ForeignKey(
                    name: "FK_Versions_Sessions_SessionId",
                    column: x => x.SessionId,
                    principalTable: "Sessions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Versions_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "VersionGroups",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                VersionId = table.Column<long>(type: "INTEGER", nullable: false),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                After_HiddenFromHome = table.Column<bool>(type: "INTEGER", nullable: true),
                After_Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                After_SortKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                Before_HiddenFromHome = table.Column<bool>(type: "INTEGER", nullable: true),
                Before_Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                Before_SortKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VersionGroups", x => x.Id);
                table.ForeignKey(
                    name: "FK_VersionGroups_Groups_GroupId",
                    column: x => x.GroupId,
                    principalTable: "Groups",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_VersionGroups_Versions_VersionId",
                    column: x => x.VersionId,
                    principalTable: "Versions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "VersionNotes",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                VersionId = table.Column<long>(type: "INTEGER", nullable: false),
                NoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                After_GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                After_Items = table.Column<string>(type: "TEXT", nullable: true),
                After_Pinned = table.Column<bool>(type: "INTEGER", nullable: true),
                After_SortKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                After_Text = table.Column<string>(type: "TEXT", maxLength: 100000, nullable: true),
                After_Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                After_Type = table.Column<int>(type: "INTEGER", nullable: true),
                Before_GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                Before_Items = table.Column<string>(type: "TEXT", nullable: true),
                Before_Pinned = table.Column<bool>(type: "INTEGER", nullable: true),
                Before_SortKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                Before_Text = table.Column<string>(type: "TEXT", maxLength: 100000, nullable: true),
                Before_Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                Before_Type = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VersionNotes", x => x.Id);
                table.ForeignKey(
                    name: "FK_VersionNotes_Notes_NoteId",
                    column: x => x.NoteId,
                    principalTable: "Notes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_VersionNotes_Versions_VersionId",
                    column: x => x.VersionId,
                    principalTable: "Versions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_VersionGroups_GroupId_Id",
            table: "VersionGroups",
            columns: new[] { "GroupId", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_VersionGroups_VersionId_GroupId",
            table: "VersionGroups",
            columns: new[] { "VersionId", "GroupId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_VersionNotes_NoteId_Id",
            table: "VersionNotes",
            columns: new[] { "NoteId", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_VersionNotes_VersionId_NoteId",
            table: "VersionNotes",
            columns: new[] { "VersionId", "NoteId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Versions_SessionId",
            table: "Versions",
            column: "SessionId");

        migrationBuilder.CreateIndex(
            name: "IX_Versions_UserId_Id",
            table: "Versions",
            columns: new[] { "UserId", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_Versions_UserId_Revision",
            table: "Versions",
            columns: new[] { "UserId", "Revision" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "VersionGroups");

        migrationBuilder.DropTable(
            name: "VersionNotes");

        migrationBuilder.DropTable(
            name: "Versions");

        // Still there when HistoryConversion didn't run
        migrationBuilder.Sql("""DROP TABLE IF EXISTS "NoteVersions";""");

        migrationBuilder.CreateTable(
            name: "NoteVersions",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                NoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                SessionId = table.Column<uint>(type: "INTEGER", nullable: true),
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                DeviceName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                Items = table.Column<string>(type: "TEXT", nullable: true),
                Kind = table.Column<int>(type: "INTEGER", nullable: false),
                Pinned = table.Column<bool>(type: "INTEGER", nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false),
                SessionKind = table.Column<int>(type: "INTEGER", nullable: true),
                SortKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Text = table.Column<string>(type: "TEXT", maxLength: 100000, nullable: true),
                Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false, defaultValue: ""),
                Type = table.Column<int>(type: "INTEGER", nullable: false),
                UpdatedAt = table.Column<string>(type: "TEXT", nullable: false),
                UserAgent = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NoteVersions", x => x.Id);
                table.ForeignKey(
                    name: "FK_NoteVersions_Notes_NoteId",
                    column: x => x.NoteId,
                    principalTable: "Notes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_NoteVersions_Sessions_SessionId",
                    column: x => x.SessionId,
                    principalTable: "Sessions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_NoteVersions_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_NoteVersions_NoteId_Id",
            table: "NoteVersions",
            columns: new[] { "NoteId", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_NoteVersions_SessionId",
            table: "NoteVersions",
            column: "SessionId");

        migrationBuilder.CreateIndex(
            name: "IX_NoteVersions_UserId_Revision",
            table: "NoteVersions",
            columns: new[] { "UserId", "Revision" });
    }
}
