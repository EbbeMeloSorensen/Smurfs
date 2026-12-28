using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Smurfs.Persistence.EFCore.AppData.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddPhotoCaptureDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CapturePrecision",
                table: "PhotoVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DateTakenEvidence",
                table: "PhotoVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EarliestCaptureDate",
                table: "PhotoVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LatestCaptureDate",
                table: "PhotoVersions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NominalDay",
                table: "PhotoVersions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NominalMonth",
                table: "PhotoVersions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NominalYear",
                table: "PhotoVersions",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CapturePrecision",
                table: "PhotoVersions");

            migrationBuilder.DropColumn(
                name: "DateTakenEvidence",
                table: "PhotoVersions");

            migrationBuilder.DropColumn(
                name: "EarliestCaptureDate",
                table: "PhotoVersions");

            migrationBuilder.DropColumn(
                name: "LatestCaptureDate",
                table: "PhotoVersions");

            migrationBuilder.DropColumn(
                name: "NominalDay",
                table: "PhotoVersions");

            migrationBuilder.DropColumn(
                name: "NominalMonth",
                table: "PhotoVersions");

            migrationBuilder.DropColumn(
                name: "NominalYear",
                table: "PhotoVersions");
        }
    }
}
