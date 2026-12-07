using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SameieHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPowerInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PowerInvoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PublicId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ChargingFacilityId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Service = table.Column<string>(type: "TEXT", nullable: false),
                    Supplier = table.Column<string>(type: "TEXT", nullable: false),
                    SupplierKey = table.Column<string>(type: "TEXT", nullable: false),
                    DocumentReference = table.Column<string>(type: "TEXT", nullable: false),
                    ReferenceKey = table.Column<string>(type: "TEXT", nullable: false),
                    InvoiceDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    PeriodFrom = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    PeriodTo = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    TotalInclVat = table.Column<decimal>(type: "TEXT", nullable: false),
                    TotalExVat = table.Column<decimal>(type: "TEXT", nullable: true),
                    VatRate = table.Column<decimal>(type: "TEXT", nullable: true),
                    VatTotal = table.Column<decimal>(type: "TEXT", nullable: true),
                    LineAmountBasis = table.Column<string>(type: "TEXT", nullable: false),
                    BilledKwh = table.Column<decimal>(type: "TEXT", nullable: true),
                    CorrectsInvoiceId = table.Column<int>(type: "INTEGER", nullable: true),
                    CorrectsReferenceText = table.Column<string>(type: "TEXT", nullable: true),
                    DiscrepancyNote = table.Column<string>(type: "TEXT", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", nullable: true),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false),
                    CheckedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CheckedBy = table.Column<string>(type: "TEXT", nullable: true),
                    InvalidReason = table.Column<string>(type: "TEXT", nullable: true),
                    InvalidatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PowerInvoices", x => x.Id);
                    table.CheckConstraint("CK_PowerInvoices_Period", "((\"PeriodFrom\" IS NULL) = (\"PeriodTo\" IS NULL)) AND (\"PeriodFrom\" IS NOT NULL OR \"Status\" IN ('Draft', 'Invalid'))");
                    table.ForeignKey(
                        name: "FK_PowerInvoices_ChargingFacilities_ChargingFacilityId",
                        column: x => x.ChargingFacilityId,
                        principalTable: "ChargingFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PowerInvoices_PowerInvoices_CorrectsInvoiceId",
                        column: x => x.CorrectsInvoiceId,
                        principalTable: "PowerInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PowerInvoiceLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PowerInvoiceId = table.Column<int>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    CostType = table.Column<string>(type: "TEXT", nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", nullable: true),
                    Unit = table.Column<string>(type: "TEXT", nullable: false),
                    UnitText = table.Column<string>(type: "TEXT", nullable: true),
                    UnitPrice = table.Column<decimal>(type: "TEXT", nullable: true),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PowerInvoiceLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PowerInvoiceLines_PowerInvoices_PowerInvoiceId",
                        column: x => x.PowerInvoiceId,
                        principalTable: "PowerInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PowerInvoiceRevisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PowerInvoiceId = table.Column<int>(type: "INTEGER", nullable: false),
                    RevisionNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    ChangeKind = table.Column<string>(type: "TEXT", nullable: false),
                    SnapshotJson = table.Column<string>(type: "TEXT", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PowerInvoiceRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PowerInvoiceRevisions_PowerInvoices_PowerInvoiceId",
                        column: x => x.PowerInvoiceId,
                        principalTable: "PowerInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PowerInvoiceLines_PowerInvoiceId",
                table: "PowerInvoiceLines",
                column: "PowerInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PowerInvoiceRevisions_PowerInvoiceId_RevisionNumber",
                table: "PowerInvoiceRevisions",
                columns: new[] { "PowerInvoiceId", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PowerInvoices_ChargingFacilityId_InvoiceDate",
                table: "PowerInvoices",
                columns: new[] { "ChargingFacilityId", "InvoiceDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PowerInvoices_CorrectsInvoiceId",
                table: "PowerInvoices",
                column: "CorrectsInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PowerInvoices_PublicId",
                table: "PowerInvoices",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PowerInvoices_SupplierKey_ReferenceKey_Kind",
                table: "PowerInvoices",
                columns: new[] { "SupplierKey", "ReferenceKey", "Kind" },
                unique: true,
                filter: "\"Status\" <> 'Invalid'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PowerInvoiceLines");

            migrationBuilder.DropTable(
                name: "PowerInvoiceRevisions");

            migrationBuilder.DropTable(
                name: "PowerInvoices");
        }
    }
}
