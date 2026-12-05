using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dpax.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205145321_IndexPackageSemVerCompatibility : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "RequiresSemVer2",
            table: "PackageVersions",
            type: "INTEGER",
            nullable: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "RequiresSemVer2", table: "PackageVersions");
    }
}
