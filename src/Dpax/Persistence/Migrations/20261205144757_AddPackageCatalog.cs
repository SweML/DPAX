using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dpax.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205144757_AddPackageCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CatalogEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                PackageVersionId = table.Column<Guid>(type: "TEXT", nullable: false),
                Sequence = table.Column<long>(type: "INTEGER", nullable: false),
                CommittedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                PublishedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                Listed = table.Column<bool>(type: "INTEGER", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CatalogEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_CatalogEvents_PackageVersions_PackageVersionId",
                    column: x => x.PackageVersionId,
                    principalTable: "PackageVersions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict
                );
            }
        );

        migrationBuilder.CreateIndex(
            name: "IX_CatalogEvents_PackageVersionId",
            table: "CatalogEvents",
            column: "PackageVersionId"
        );

        migrationBuilder.CreateIndex(
            name: "IX_CatalogEvents_Sequence",
            table: "CatalogEvents",
            column: "Sequence",
            unique: true
        );

        // Existing versions start the catalog at their current listing state.
        migrationBuilder.Sql(
            """
            WITH existing AS (
                SELECT Id, IsListed, PublishedAtUtc,
                       ROW_NUMBER() OVER (ORDER BY PublishedAtUtc, Id) AS Sequence,
                       MAX(PublishedAtUtc) OVER () AS LastPublished
                FROM PackageVersions
            )
            INSERT INTO CatalogEvents
                (Id, PackageVersionId, Sequence, CommittedAtUtcTicks, PublishedAtUtcTicks, Listed)
            SELECT Id, Id, Sequence,
                   MAX(LastPublished, 621355968000000000 + 10000000 * unixepoch()) + Sequence,
                   CASE WHEN IsListed THEN PublishedAtUtc ELSE 599266080000000000 END,
                   IsListed
            FROM existing;
            """
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "CatalogEvents");
    }
}
