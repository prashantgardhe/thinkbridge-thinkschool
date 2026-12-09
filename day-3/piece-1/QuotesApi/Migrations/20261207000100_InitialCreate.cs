using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QuotesApi.Infrastructure;

#nullable disable

namespace QuotesApi.Migrations;

[DbContext(typeof(QuotesDbContext))]
[Migration("20261207000100_InitialCreate")]
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Quotes",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Author = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                Text = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Quotes", x => x.Id));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "Quotes");
    }
}
