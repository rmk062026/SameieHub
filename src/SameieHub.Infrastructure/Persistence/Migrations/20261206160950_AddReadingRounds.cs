using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SameieHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReadingRounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReadingRounds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PublicId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ChargingFacilityId = table.Column<int>(type: "INTEGER", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false),
                    CheckedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CancelReason = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadingRounds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReadingRounds_ChargingFacilities_ChargingFacilityId",
                        column: x => x.ChargingFacilityId,
                        principalTable: "ChargingFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReadingRoundMeters",
                columns: table => new
                {
                    ReadingRoundId = table.Column<int>(type: "INTEGER", nullable: false),
                    MeterId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadingRoundMeters", x => new { x.ReadingRoundId, x.MeterId });
                    table.ForeignKey(
                        name: "FK_ReadingRoundMeters_Meters_MeterId",
                        column: x => x.MeterId,
                        principalTable: "Meters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReadingRoundMeters_ReadingRounds_ReadingRoundId",
                        column: x => x.ReadingRoundId,
                        principalTable: "ReadingRounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReadingRoundReadings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ReadingRoundId = table.Column<int>(type: "INTEGER", nullable: false),
                    ReadingId = table.Column<int>(type: "INTEGER", nullable: false),
                    LinkedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadingRoundReadings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReadingRoundReadings_MeterReadings_ReadingId",
                        column: x => x.ReadingId,
                        principalTable: "MeterReadings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReadingRoundReadings_ReadingRounds_ReadingRoundId",
                        column: x => x.ReadingRoundId,
                        principalTable: "ReadingRounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRoundMeters_MeterId",
                table: "ReadingRoundMeters",
                column: "MeterId");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRoundReadings_ReadingId",
                table: "ReadingRoundReadings",
                column: "ReadingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRoundReadings_ReadingRoundId",
                table: "ReadingRoundReadings",
                column: "ReadingRoundId");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRounds_ChargingFacilityId",
                table: "ReadingRounds",
                column: "ChargingFacilityId",
                unique: true,
                filter: "\"Status\" = 'Draft'");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRounds_ChargingFacilityId_ReadAt",
                table: "ReadingRounds",
                columns: new[] { "ChargingFacilityId", "ReadAt" },
                unique: true,
                filter: "\"Status\" <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRounds_PublicId",
                table: "ReadingRounds",
                column: "PublicId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReadingRoundMeters");

            migrationBuilder.DropTable(
                name: "ReadingRoundReadings");

            migrationBuilder.DropTable(
                name: "ReadingRounds");
        }
    }
}
