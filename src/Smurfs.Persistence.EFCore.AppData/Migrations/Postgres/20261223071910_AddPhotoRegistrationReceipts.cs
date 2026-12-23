using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smurfs.Persistence.EFCore.AppData.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddPhotoRegistrationReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PhotoRegistrationReceipts",
                columns: table => new
                {
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PhotoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PhotoAssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    PhotoImportSourceId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoRegistrationReceipts", x => x.OperationId);
                    table.ForeignKey(
                        name: "FK_PhotoRegistrationReceipts_PhotoAssets_PhotoAssetId",
                        column: x => x.PhotoAssetId,
                        principalTable: "PhotoAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoRegistrationReceipts_PhotoImportSources_PhotoImportSou~",
                        column: x => x.PhotoImportSourceId,
                        principalTable: "PhotoImportSources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoRegistrationReceipts_Photos_PhotoId",
                        column: x => x.PhotoId,
                        principalTable: "Photos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoRegistrationReceipts_PhotoAssetId",
                table: "PhotoRegistrationReceipts",
                column: "PhotoAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoRegistrationReceipts_PhotoId",
                table: "PhotoRegistrationReceipts",
                column: "PhotoId");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoRegistrationReceipts_PhotoImportSourceId",
                table: "PhotoRegistrationReceipts",
                column: "PhotoImportSourceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhotoRegistrationReceipts");
        }
    }
}
