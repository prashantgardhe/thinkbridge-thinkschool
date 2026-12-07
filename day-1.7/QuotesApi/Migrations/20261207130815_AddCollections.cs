using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuotesApi.Migrations;

/// <inheritdoc />
public partial class _20261207130815_AddCollections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Collections",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                OwnerId = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Collections", x => x.Id);
            });

        // migrationBuilder.CreateTable(
        //     name: "Quotes",
        //     columns: table => new
        //     {
        //         Id = table.Column<int>(type: "INTEGER", nullable: false)
        //             .Annotation("Sqlite:Autoincrement", true),
        //         Author = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
        //         Text = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false)
        //     },
        //     constraints: table =>
        //     {
        //         table.PrimaryKey("PK_Quotes", x => x.Id);
        //     });

        migrationBuilder.CreateTable(
            name: "CollectionItems",
            columns: table => new
            {
                QuoteId = table.Column<int>(type: "INTEGER", nullable: false),
                CollectionId = table.Column<int>(type: "INTEGER", nullable: false),
                AddedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CollectionItems", x => new { x.CollectionId, x.QuoteId });
                table.ForeignKey(
                    name: "FK_CollectionItems_Collections_CollectionId",
                    column: x => x.CollectionId,
                    principalTable: "Collections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CollectionItems");

        // migrationBuilder.DropTable(
        //     name: "Quotes");

        migrationBuilder.DropTable(
            name: "Collections");
    }
}
