using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dpax.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205141939_AddPackageTypes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PackageTypes",
            table: "PackageVersions",
            type: "TEXT",
            nullable: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PackageTypes",
            table: "PackageVersions"
        );
    }
}
