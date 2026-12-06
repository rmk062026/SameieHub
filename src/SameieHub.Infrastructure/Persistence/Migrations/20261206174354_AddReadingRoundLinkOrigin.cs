using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SameieHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReadingRoundLinkOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReadingRoundReadings_ReadingId",
                table: "ReadingRoundReadings");

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "ReadingRoundReadings",
                type: "TEXT",
                nullable: false,
                defaultValue: "LinkedLater");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReleasedAt",
                table: "ReadingRoundReadings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRoundReadings_ReadingId",
                table: "ReadingRoundReadings",
                column: "ReadingId",
                unique: true,
                filter: "\"ReleasedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReadingRoundReadings_ReadingId",
                table: "ReadingRoundReadings");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "ReadingRoundReadings");

            migrationBuilder.DropColumn(
                name: "ReleasedAt",
                table: "ReadingRoundReadings");

            migrationBuilder.CreateIndex(
                name: "IX_ReadingRoundReadings_ReadingId",
                table: "ReadingRoundReadings",
                column: "ReadingId",
                unique: true);
        }
    }
}
