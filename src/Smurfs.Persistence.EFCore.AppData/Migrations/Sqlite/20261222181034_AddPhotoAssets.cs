using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smurfs.Persistence.EFCore.AppData.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddPhotoAssets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PhotoAssetId",
                table: "PhotoVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PhotoAssets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    RelativePath = table.Column<string>(type: "TEXT", nullable: false),
                    FileHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    FileSize = table.Column<long>(type: "INTEGER", nullable: false),
                    FileType = table.Column<string>(type: "TEXT", nullable: false),
                    Width = table.Column<int>(type: "INTEGER", nullable: true),
                    Height = table.Column<int>(type: "INTEGER", nullable: true),
                    Orientation = table.Column<int>(type: "INTEGER", nullable: true),
                    CameraMake = table.Column<string>(type: "TEXT", nullable: true),
                    CameraModel = table.Column<string>(type: "TEXT", nullable: true),
                    NormalizedRelativePath = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoAssets", x => x.Id);
                    table.CheckConstraint("CK_PhotoAssets_FileSize", "\"FileSize\" >= 0");
                });

            migrationBuilder.CreateTable(
                name: "PhotoImportSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PhotoAssetId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OriginalFileName = table.Column<string>(type: "TEXT", nullable: false),
                    OriginalRelativePath = table.Column<string>(type: "TEXT", nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ExtractedMetadata = table.Column<string>(type: "TEXT", nullable: true),
                    NormalizedOriginalRelativePath = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoImportSources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhotoImportSources_PhotoAssets_PhotoAssetId",
                        column: x => x.PhotoAssetId,
                        principalTable: "PhotoAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoVersions_PhotoAssetId",
                table: "PhotoVersions",
                column: "PhotoAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoAssets_FileHash",
                table: "PhotoAssets",
                column: "FileHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhotoAssets_NormalizedRelativePath",
                table: "PhotoAssets",
                column: "NormalizedRelativePath",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhotoImportSources_PhotoAssetId",
                table: "PhotoImportSources",
                column: "PhotoAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoImportSources_Source_Path_Asset",
                table: "PhotoImportSources",
                columns: new[] { "SourceId", "NormalizedOriginalRelativePath", "PhotoAssetId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_PhotoVersions_PhotoAssets_PhotoAssetId",
                table: "PhotoVersions",
                column: "PhotoAssetId",
                principalTable: "PhotoAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // SQLite defers rebuilding PhotoVersions until after the principal table is dropped.
            migrationBuilder.Sql("""UPDATE "PhotoVersions" SET "PhotoAssetId" = NULL WHERE "PhotoAssetId" IS NOT NULL""");

            migrationBuilder.DropForeignKey(
                name: "FK_PhotoVersions_PhotoAssets_PhotoAssetId",
                table: "PhotoVersions");

            migrationBuilder.DropTable(
                name: "PhotoImportSources");

            migrationBuilder.DropTable(
                name: "PhotoAssets");

            migrationBuilder.DropIndex(
                name: "IX_PhotoVersions_PhotoAssetId",
                table: "PhotoVersions");

            migrationBuilder.DropColumn(
                name: "PhotoAssetId",
                table: "PhotoVersions");
        }
    }
}
