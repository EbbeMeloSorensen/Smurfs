using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smurfs.Persistence.EFCore.AppData.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddTermRelations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TermRelations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TermRelations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TermRelationVersions",
                columns: table => new
                {
                    ArchiveId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RelationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SubjectTermId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ObjectTermId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    SupersededAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TermRelationVersions", x => x.ArchiveId);
                    table.ForeignKey(
                        name: "FK_TermRelationVersions_TermRelations_RelationId",
                        column: x => x.RelationId,
                        principalTable: "TermRelations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TermRelationVersions_Terms_ObjectTermId",
                        column: x => x.ObjectTermId,
                        principalTable: "Terms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TermRelationVersions_Terms_SubjectTermId",
                        column: x => x.SubjectTermId,
                        principalTable: "Terms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TermRelationVersions_ObjectTermId",
                table: "TermRelationVersions",
                column: "ObjectTermId");

            migrationBuilder.CreateIndex(
                name: "IX_TermRelationVersions_RelationId_SupersededAt",
                table: "TermRelationVersions",
                columns: new[] { "RelationId", "SupersededAt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TermRelationVersions_SubjectTermId",
                table: "TermRelationVersions",
                column: "SubjectTermId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TermRelationVersions");

            migrationBuilder.DropTable(
                name: "TermRelations");
        }
    }
}
