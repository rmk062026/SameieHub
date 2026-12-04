using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SameieHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMeterReadingHistory : Migration
    {
        /// <summary>A random (version 4) GUID, written in upper case as EF Core stores GUIDs in SQLite. It is evaluated once per row.</summary>
        private const string NewGuidSql =
            "upper(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-4' || substr(hex(randomblob(2)), 2) || '-' "
            + "|| substr('89AB', abs(random() % 4) + 1, 1) || substr(hex(randomblob(2)), 2) || '-' || hex(randomblob(6)))";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MeterReadings_MeterId_ReadAt",
                table: "MeterReadings");

            migrationBuilder.AddColumn<Guid>(
                name: "PublicId",
                table: "Meters",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "MeterReadings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PublicId",
                table: "MeterReadings",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Rows from earlier versions get their own id before the unique indexes are made.
            migrationBuilder.Sql($"UPDATE \"Meters\" SET \"PublicId\" = {NewGuidSql};");
            migrationBuilder.Sql($"UPDATE \"MeterReadings\" SET \"PublicId\" = {NewGuidSql};");

            migrationBuilder.CreateTable(
                name: "MeterReadingRevisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ReadingId = table.Column<int>(type: "INTEGER", nullable: false),
                    ReadingPublicId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeterId = table.Column<int>(type: "INTEGER", nullable: false),
                    RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    ChangeKind = table.Column<string>(type: "TEXT", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Kwh = table.Column<decimal>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: true),
                    ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterReadingRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeterReadingRevisions_MeterReadings_ReadingId",
                        column: x => x.ReadingId,
                        principalTable: "MeterReadings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterReadingRevisions_Meters_MeterId",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Meters_PublicId",
                table: "Meters",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_MeterId_ReadAt",
                table: "MeterReadings",
                columns: new[] { "MeterId", "ReadAt" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_PublicId",
                table: "MeterReadings",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadingRevisions_MeterId",
                table: "MeterReadingRevisions",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadingRevisions_ReadingId_RevisionNumber",
                table: "MeterReadingRevisions",
                columns: new[] { "ReadingId", "RevisionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeterReadingRevisions");

            migrationBuilder.DropIndex(
                name: "IX_Meters_PublicId",
                table: "Meters");

            migrationBuilder.DropIndex(
                name: "IX_MeterReadings_MeterId_ReadAt",
                table: "MeterReadings");

            migrationBuilder.DropIndex(
                name: "IX_MeterReadings_PublicId",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "PublicId",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "MeterReadings");

            migrationBuilder.DropColumn(
                name: "PublicId",
                table: "MeterReadings");

            migrationBuilder.CreateIndex(
                name: "IX_MeterReadings_MeterId_ReadAt",
                table: "MeterReadings",
                columns: new[] { "MeterId", "ReadAt" },
                unique: true);
        }
    }
}
