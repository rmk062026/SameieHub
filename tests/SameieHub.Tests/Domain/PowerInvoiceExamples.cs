using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

/// <summary>
/// The two made-up invoices of the M3 plan, with neutral supplier names. Every number is invented. They are test examples,
/// not a statement of how real invoices look.
/// </summary>
internal static class PowerInvoiceExamples
{
    public const string GridSupplier = "Testnett";
    public const string GridReference = "TEST-NETT-2026-011";
    public const string SupplySupplier = "Testkraft AS";
    public const string SupplyReference = "TEST-KRAFT-2026-011";

    /// <summary>Grid rent: four lines excluding VAT, 808.00 + 202.00 = 1010.00, 1200 kWh.</summary>
    public static PowerInvoiceInput GridInvoice() => new()
    {
        Supplier = GridSupplier,
        DocumentReference = GridReference,
        Service = InvoiceServiceKind.Grid,
        InvoiceDate = new DateOnly(2026, 12, 2),
        DueDate = new DateOnly(2026, 12, 16),
        PeriodFrom = new DateOnly(2026, 11, 1),
        PeriodTo = new DateOnly(2026, 11, 30),
        TotalExVat = 808.00m,
        VatRate = 25m,
        VatTotal = 202.00m,
        TotalInclVat = 1010.00m,
        LineAmountBasis = LineAmountBasis.ExVat,
        BilledKwh = 1200m,
        Lines =
        [
            new PowerInvoiceLineInput("Energiledd dag", 256.00m, InvoiceLineKind.GridRent, InvoiceCostType.Variable, 800m, InvoiceLineUnit.Kwh, null, 0.32m),
            new PowerInvoiceLineInput("Energiledd natt/helg", 88.00m, InvoiceLineKind.GridRent, InvoiceCostType.Variable, 400m, InvoiceLineUnit.Kwh, null, 0.22m),
            new PowerInvoiceLineInput("Kapasitetsledd", 350.00m, InvoiceLineKind.GridRent, InvoiceCostType.Fixed, 1m, InvoiceLineUnit.Month, null, 350.00m),
            new PowerInvoiceLineInput("Forbruksavgift", 114.00m, InvoiceLineKind.Tax, InvoiceCostType.Variable, 1200m, InvoiceLineUnit.Kwh, null, 0.095m)
        ]
    };

    /// <summary>Electricity supply: two lines excluding VAT, 913.00 + 228.25 = 1141.25, the same 1200 kWh as the grid invoice.</summary>
    public static PowerInvoiceInput SupplyInvoice() => new()
    {
        Supplier = SupplySupplier,
        DocumentReference = SupplyReference,
        Service = InvoiceServiceKind.Energy,
        InvoiceDate = new DateOnly(2026, 12, 3),
        DueDate = new DateOnly(2026, 12, 17),
        PeriodFrom = new DateOnly(2026, 11, 1),
        PeriodTo = new DateOnly(2026, 11, 30),
        TotalExVat = 913.00m,
        VatRate = 25m,
        VatTotal = 228.25m,
        TotalInclVat = 1141.25m,
        LineAmountBasis = LineAmountBasis.ExVat,
        BilledKwh = 1200m,
        Lines =
        [
            new PowerInvoiceLineInput("Strømforbruk", 864.00m, InvoiceLineKind.Energy, InvoiceCostType.Variable, 1200m, InvoiceLineUnit.Kwh, null, 0.72m),
            new PowerInvoiceLineInput("Fast månedsbeløp", 49.00m, InvoiceLineKind.Other, InvoiceCostType.Fixed)
        ]
    };

    /// <summary>The simplest registration: only what the standard form asks for.</summary>
    public static PowerInvoiceInput TotalOnly() => new()
    {
        Supplier = SupplySupplier,
        DocumentReference = "TEST-ENKEL-001",
        InvoiceDate = new DateOnly(2026, 12, 3),
        PeriodFrom = new DateOnly(2026, 10, 1),
        PeriodTo = new DateOnly(2026, 10, 31),
        TotalInclVat = 500.00m
    };

    public static PowerInvoiceInput CreditNote() => new()
    {
        Supplier = SupplySupplier,
        DocumentReference = "TEST-KREDIT-001",
        Kind = InvoiceKind.CreditNote,
        InvoiceDate = new DateOnly(2026, 12, 5),
        PeriodFrom = new DateOnly(2026, 11, 1),
        PeriodTo = new DateOnly(2026, 11, 30),
        TotalInclVat = -250.00m,
        BilledKwh = -100m,
        LineAmountBasis = LineAmountBasis.InclVat,
        Lines = [new PowerInvoiceLineInput("Kreditert strøm", -250.00m, InvoiceLineKind.Energy, InvoiceCostType.Variable, -100m, InvoiceLineUnit.Kwh, null, 2.50m)]
    };
}
