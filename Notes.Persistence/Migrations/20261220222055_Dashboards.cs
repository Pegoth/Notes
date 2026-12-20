using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notes.Persistence.Migrations;

/// <inheritdoc />
public partial class Dashboards : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Dashboards",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<uint>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                SortKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Columns = table.Column<int>(type: "INTEGER", nullable: false),
                Rows = table.Column<int>(type: "INTEGER", nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<string>(type: "TEXT", nullable: false),
                DeletedAt = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Dashboards", x => x.Id);
                table.ForeignKey(
                    name: "FK_Dashboards_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DashboardItems",
            columns: table => new
            {
                DashboardId = table.Column<Guid>(type: "TEXT", nullable: false),
                Page = table.Column<Guid>(type: "TEXT", nullable: false),
                NoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                X = table.Column<int>(type: "INTEGER", nullable: false),
                Y = table.Column<int>(type: "INTEGER", nullable: false),
                Width = table.Column<int>(type: "INTEGER", nullable: false),
                Height = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DashboardItems", x => new { x.DashboardId, x.Page, x.NoteId });
                table.ForeignKey(
                    name: "FK_DashboardItems_Dashboards_DashboardId",
                    column: x => x.DashboardId,
                    principalTable: "Dashboards",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DashboardItems_NoteId",
            table: "DashboardItems",
            column: "NoteId");

        migrationBuilder.CreateIndex(
            name: "IX_Dashboards_UserId_Revision",
            table: "Dashboards",
            columns: new[] { "UserId", "Revision" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DashboardItems");

        migrationBuilder.DropTable(
            name: "Dashboards");
    }
}
