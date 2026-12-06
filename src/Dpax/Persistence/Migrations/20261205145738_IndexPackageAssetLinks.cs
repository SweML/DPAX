using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dpax.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205145738_IndexPackageAssetLinks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "AssetLinksIndexed",
            table: "PackageVersions",
            type: "INTEGER",
            nullable: false,
            defaultValue: false
        );

        migrationBuilder.AddColumn<string>(
            name: "IconLink",
            table: "PackageVersions",
            type: "TEXT",
            nullable: true
        );

        migrationBuilder.AddColumn<string>(
            name: "LicenseExpression",
            table: "PackageVersions",
            type: "TEXT",
            nullable: true
        );

        migrationBuilder.AddColumn<string>(
            name: "LicenseLink",
            table: "PackageVersions",
            type: "TEXT",
            nullable: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "AssetLinksIndexed", table: "PackageVersions");

        migrationBuilder.DropColumn(name: "IconLink", table: "PackageVersions");

        migrationBuilder.DropColumn(name: "LicenseExpression", table: "PackageVersions");

        migrationBuilder.DropColumn(name: "LicenseLink", table: "PackageVersions");
    }
}
