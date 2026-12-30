using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dpax.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222085544_FeedKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FeedKeys",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(
                    type: "TEXT",
                    maxLength: 100,
                    nullable: false
                ),
                Digest = table.Column<string>(
                    type: "TEXT",
                    maxLength: 64,
                    nullable: false
                ),
                CanWrite = table.Column<bool>(type: "INTEGER", nullable: false),
                CreatedAtUtc = table.Column<long>(
                    type: "INTEGER",
                    nullable: false
                ),
                ExpiresAtUtc = table.Column<long>(
                    type: "INTEGER",
                    nullable: false
                ),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeedKeys", x => x.Id);
            }
        );

        migrationBuilder.CreateIndex(
            name: "IX_FeedKeys_Digest",
            table: "FeedKeys",
            column: "Digest",
            unique: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "FeedKeys");
    }
}
