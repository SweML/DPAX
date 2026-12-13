using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dpax.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205082145_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Packages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                NormalizedId = table.Column<string>(
                    type: "TEXT",
                    maxLength: 100,
                    nullable: false,
                    collation: "NOCASE"
                ),
                DisplayId = table.Column<string>(
                    type: "TEXT",
                    maxLength: 100,
                    nullable: false
                ),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Packages", x => x.Id);
            }
        );

        migrationBuilder.CreateTable(
            name: "PackageVersions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                PackageId = table.Column<Guid>(
                    type: "TEXT",
                    nullable: false
                ),
                Version = table.Column<string>(
                    type: "TEXT",
                    nullable: false
                ),
                NormalizedVersion = table.Column<string>(
                    type: "TEXT",
                    maxLength: 255,
                    nullable: false,
                    collation: "NOCASE"
                ),
                IsPrerelease = table.Column<bool>(
                    type: "INTEGER",
                    nullable: false
                ),
                Authors = table.Column<string>(
                    type: "TEXT",
                    nullable: false
                ),
                Description = table.Column<string>(
                    type: "TEXT",
                    nullable: false
                ),
                Title = table.Column<string>(
                    type: "TEXT",
                    nullable: true
                ),
                Tags = table.Column<string>(
                    type: "TEXT",
                    nullable: true
                ),
                ProjectUrl = table.Column<string>(
                    type: "TEXT",
                    nullable: true
                ),
                IsListed = table.Column<bool>(
                    type: "INTEGER",
                    nullable: false
                ),
                PublishedAtUtc = table.Column<long>(
                    type: "INTEGER",
                    nullable: false
                ),
                PackageSizeBytes = table.Column<long>(
                    type: "INTEGER",
                    nullable: false
                ),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PackageVersions", x => x.Id);
                table.ForeignKey(
                    name: "FK_PackageVersions_Packages_PackageId",
                    column: x => x.PackageId,
                    principalTable: "Packages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict
                );
            }
        );

        migrationBuilder.CreateIndex(
            name: "IX_Packages_NormalizedId",
            table: "Packages",
            column: "NormalizedId",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_PackageVersions_PackageId_NormalizedVersion",
            table: "PackageVersions",
            columns: new[] { "PackageId", "NormalizedVersion" },
            unique: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "PackageVersions");

        migrationBuilder.DropTable(name: "Packages");
    }
}
