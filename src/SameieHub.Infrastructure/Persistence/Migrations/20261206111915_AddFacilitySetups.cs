using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SameieHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFacilitySetups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Meters_KindFields",
                table: "Meters");

            migrationBuilder.CreateTable(
                name: "FacilitySetups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ChargingFacilityId = table.Column<int>(type: "INTEGER", nullable: false),
                    ValidFrom = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SubMeterCount = table.Column<int>(type: "INTEGER", nullable: false),
                    ConfirmedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PhysicallyVerifiedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    Source = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacilitySetups", x => x.Id);
                    table.CheckConstraint("CK_FacilitySetups_Count", "\"SubMeterCount\" BETWEEN 0 AND 1000");
                    table.ForeignKey(
                        name: "FK_FacilitySetups_ChargingFacilities_ChargingFacilityId",
                        column: x => x.ChargingFacilityId,
                        principalTable: "ChargingFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meters_KindFields",
                table: "Meters",
                sql: "(\"Kind\" = 'Main' AND \"EvChargerId\" IS NULL AND \"CabinetNumber\" IS NULL) OR (\"Kind\" = 'Sub' AND \"EvChargerId\" IS NOT NULL AND \"CabinetNumber\" IS NOT NULL AND \"CabinetNumber\" BETWEEN 1 AND 99)");

            migrationBuilder.CreateIndex(
                name: "IX_FacilitySetups_ChargingFacilityId_ValidFrom",
                table: "FacilitySetups",
                columns: new[] { "ChargingFacilityId", "ValidFrom" });

            // Version 1 required eight sub meters. The statement of the count is made only when exactly eight places with a
            // sub meter are registered, and it is marked as an assumption that has not been checked at the facility.
            // With any other number no statement is made: the owner must state the count.
            migrationBuilder.Sql(
                "INSERT INTO \"FacilitySetups\" (\"ChargingFacilityId\", \"ValidFrom\", \"SubMeterCount\", \"ConfirmedAt\", "
                + "\"PhysicallyVerifiedAt\", \"Reason\", \"Source\") "
                + "SELECT f.\"Id\", '2000-01-01 00:00:00', 8, strftime('%Y-%m-%d %H:%M:%f', 'now'), NULL, "
                + "'Overført fra versjon 1: åtte undermålere var registrert. Ikke kontrollert ved anlegget.', 'TransferredFromVersion1' "
                + "FROM \"ChargingFacilities\" f "
                + "WHERE (SELECT COUNT(DISTINCT m.\"EvChargerId\") FROM \"Meters\" m WHERE m.\"Kind\" = 'Sub' "
                + "AND NOT (m.\"RetiredAt\" IS NOT NULL AND m.\"InstalledAt\" = m.\"RetiredAt\")) = 8");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FacilitySetups");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Meters_KindFields",
                table: "Meters");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Meters_KindFields",
                table: "Meters",
                sql: "(\"Kind\" = 'Main' AND \"EvChargerId\" IS NULL AND \"CabinetNumber\" IS NULL) OR (\"Kind\" = 'Sub' AND \"EvChargerId\" IS NOT NULL AND \"CabinetNumber\" IS NOT NULL AND \"CabinetNumber\" IN (1, 2))");
        }
    }
}
