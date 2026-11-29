using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smurfs.Persistence.EFCore.AppData.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class DerivePersonLifespanBounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EarliestPossibleBirthDate",
                table: "PersonVersions");

            migrationBuilder.DropColumn(
                name: "LatestPossibleDeathDate",
                table: "PersonVersions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "EarliestPossibleBirthDate",
                table: "PersonVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LatestPossibleDeathDate",
                table: "PersonVersions",
                type: "TEXT",
                nullable: true);
        }
    }
}
