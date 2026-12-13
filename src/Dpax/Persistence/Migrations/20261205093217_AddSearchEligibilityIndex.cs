using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dpax.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205093217_AddSearchEligibilityIndex
    : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_PackageVersions_PackageId_IsListed_IsPrerelease",
            table: "PackageVersions",
            columns: new[] { "PackageId", "IsListed", "IsPrerelease" }
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PackageVersions_PackageId_IsListed_IsPrerelease",
            table: "PackageVersions"
        );
    }
}
