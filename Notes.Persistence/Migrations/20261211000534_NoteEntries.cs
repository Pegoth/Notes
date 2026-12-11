using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class NoteEntries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "NoteEntries",
            columns: table => new
            {
                NoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ParentId = table.Column<Guid>(type: "TEXT", nullable: true),
                Position = table.Column<int>(type: "INTEGER", nullable: false),
                Text = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                Checked = table.Column<bool>(type: "INTEGER", nullable: false),
                Collapsed = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NoteEntries", x => new { x.NoteId, x.Id });
                table.ForeignKey(
                    name: "FK_NoteEntries_NoteEntries_NoteId_ParentId",
                    columns: x => new { x.NoteId, x.ParentId },
                    principalTable: "NoteEntries",
                    principalColumns: new[] { "NoteId", "Id" });
                table.ForeignKey(
                    name: "FK_NoteEntries_Notes_NoteId",
                    column: x => x.NoteId,
                    principalTable: "Notes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_NoteEntries_NoteId_ParentId",
            table: "NoteEntries",
            columns: new[] { "NoteId", "ParentId" });

        // Copies the JSON trees into rows. json_tree lists every array and object of a tree: an entry is an object, its parent node is the array holding it
        // (its key is the entry's position), and that array's parent is the parent entry, or nothing at the root. The JSON was written with
        // JsonSerializerDefaults.Web, so its names are camelCase and its Guids lowercase; EF stores Guids in uppercase.
        migrationBuilder.Sql("""
            CREATE TEMP TABLE ItemNodes AS
                SELECT n.Id AS NoteId, j.id AS NodeId, j.parent AS ParentNodeId, j.key AS Position, j.type AS Type, j.value AS Value
                FROM Notes n, json_tree(n.Items) j
                WHERE n.Items IS NOT NULL;

            CREATE INDEX temp.IX_ItemNodes ON ItemNodes (NoteId, NodeId);

            INSERT INTO NoteEntries (NoteId, Id, ParentId, Position, Text, Checked, Collapsed)
                SELECT e.NoteId,
                       upper(json_extract(e.Value, '$.id')),
                       upper(json_extract(p.Value, '$.id')),
                       e.Position,
                       json_extract(e.Value, '$.text'),
                       json_extract(e.Value, '$.checked'),
                       json_extract(e.Value, '$.collapsed')
                FROM ItemNodes e
                JOIN ItemNodes a ON a.NoteId = e.NoteId AND a.NodeId = e.ParentNodeId
                LEFT JOIN ItemNodes p ON p.NoteId = e.NoteId AND p.NodeId = a.ParentNodeId
                WHERE e.Type = 'object';

            DROP TABLE ItemNodes;
            """);

        // In place (SQLite 3.35+) instead of EF's table rebuild, which turns foreign keys off outside the transaction
        migrationBuilder.Sql("""ALTER TABLE "Notes" DROP COLUMN "Items";""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The checklists are not copied back: Items comes back empty
        migrationBuilder.DropTable(
            name: "NoteEntries");

        migrationBuilder.AddColumn<string>(
            name: "Items",
            table: "Notes",
            type: "TEXT",
            nullable: true);
    }
}
