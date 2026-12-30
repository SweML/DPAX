using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace Dpax.Persistence.Migrations;

public partial class _20261222085354_AccountActivity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "CreatedAtUtc",
            table: "AspNetUsers",
            type: "TEXT",
            nullable: true
        );
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LastLoginAtUtc",
            table: "AspNetUsers",
            type: "TEXT",
            nullable: true
        );
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "CreatedAtUtc", table: "AspNetUsers");
        migrationBuilder.DropColumn(
            name: "LastLoginAtUtc",
            table: "AspNetUsers"
        );
    }
}
