using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SameieHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPhysicalMeters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Meters_ChargingFacilityId",
                table: "Meters");

            migrationBuilder.DropIndex(
                name: "IX_Meters_EvChargerId",
                table: "Meters");

            migrationBuilder.AddColumn<DateTime>(
                name: "InstalledAt",
                table: "Meters",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RetiredAt",
                table: "Meters",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SerialNumber",
                table: "Meters",
                type: "TEXT",
                nullable: true,
                collation: "NOCASE");

            migrationBuilder.CreateTable(
                name: "MeterExternalIds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Source = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    ExternalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MeterId = table.Column<int>(type: "INTEGER", nullable: false),
                    ValidFrom = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ValidTo = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LinkedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RemovedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    RemovalReason = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterExternalIds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeterExternalIds_Meters_MeterId",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MeterReplacements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OldMeterId = table.Column<int>(type: "INTEGER", nullable: false),
                    NewMeterId = table.Column<int>(type: "INTEGER", nullable: false),
                    ReplacedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    RegisteredAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndReadingId = table.Column<int>(type: "INTEGER", nullable: true),
                    StartReadingId = table.Column<int>(type: "INTEGER", nullable: true),
                    AnnulledAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AnnulReason = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeterReplacements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeterReplacements_MeterReadings_EndReadingId",
                        column: x => x.EndReadingId,
                        principalTable: "MeterReadings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterReplacements_MeterReadings_StartReadingId",
                        column: x => x.StartReadingId,
                        principalTable: "MeterReadings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterReplacements_Meters_NewMeterId",
                        column: x => x.NewMeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MeterReplacements_Meters_OldMeterId",
                        column: x => x.OldMeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Meters_ChargingFacilityId",
                table: "Meters",
                column: "ChargingFacilityId",
                unique: true,
                filter: "\"Kind\" = 'Main' AND \"RetiredAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Meters_EvChargerId",
                table: "Meters",
                column: "EvChargerId",
                unique: true,
                filter: "\"RetiredAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Meters_SerialNumber",
                table: "Meters",
                column: "SerialNumber",
                unique: true,
                filter: "\"RetiredAt\" IS NULL AND \"SerialNumber\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MeterExternalIds_MeterId",
                table: "MeterExternalIds",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterExternalIds_Source_ExternalId_ValidFrom",
                table: "MeterExternalIds",
                columns: new[] { "Source", "ExternalId", "ValidFrom" },
                unique: true,
                filter: "\"RemovedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MeterReplacements_EndReadingId",
                table: "MeterReplacements",
                column: "EndReadingId");

            migrationBuilder.CreateIndex(
                name: "IX_MeterReplacements_NewMeterId",
                table: "MeterReplacements",
                column: "NewMeterId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeterReplacements_OldMeterId",
                table: "MeterReplacements",
                column: "OldMeterId",
                unique: true,
                filter: "\"AnnulledAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MeterReplacements_StartReadingId",
                table: "MeterReplacements",
                column: "StartReadingId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeterExternalIds");

            migrationBuilder.DropTable(
                name: "MeterReplacements");

            migrationBuilder.DropIndex(
                name: "IX_Meters_ChargingFacilityId",
                table: "Meters");

            migrationBuilder.DropIndex(
                name: "IX_Meters_EvChargerId",
                table: "Meters");

            migrationBuilder.DropIndex(
                name: "IX_Meters_SerialNumber",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "InstalledAt",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "RetiredAt",
                table: "Meters");

            migrationBuilder.DropColumn(
                name: "SerialNumber",
                table: "Meters");

            migrationBuilder.CreateIndex(
                name: "IX_Meters_ChargingFacilityId",
                table: "Meters",
                column: "ChargingFacilityId",
                unique: true,
                filter: "\"Kind\" = 'Main'");

            migrationBuilder.CreateIndex(
                name: "IX_Meters_EvChargerId",
                table: "Meters",
                column: "EvChargerId",
                unique: true);
        }
    }
}
