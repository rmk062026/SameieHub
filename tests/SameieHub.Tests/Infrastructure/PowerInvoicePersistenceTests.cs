using Microsoft.Data.Sqlite;
using SameieHub.Domain;
using SameieHub.Tests.Domain;
using static SameieHub.Tests.Domain.PowerInvoiceExamples;

namespace SameieHub.Tests.Infrastructure;

/// <summary>Power invoices against a real temporary SQLite database, made through the same migrations as the application.</summary>
public class PowerInvoicePersistenceTests
{
    private static async Task<SqliteTestDatabase> CreateWithFacilityAsync()
    {
        var database = await SqliteTestDatabase.CreateAsync();
        await database.Charging.SetUpFacilityAsync("Felles ladeanlegg");

        return database;
    }

    private static async Task<PowerInvoiceProblem?> ProblemOfAsync(Func<Task> action)
    {
        try
        {
            await action();

            return null;
        }
        catch (PowerInvoiceException exception)
        {
            return exception.Problem;
        }
    }

    private static async Task ExpectConstraintFailureAsync(SqliteTestDatabase database, string sql)
    {
        var exception = await Assert.ThrowsAsync<SqliteException>(() => database.ExecuteSqlAsync(sql));
        Assert.Equal(19, exception.SqliteErrorCode);
    }

    [Fact]
    public async Task BothExampleInvoices_AreStoredWithEveryFigure_AndKeepThemAfterARestart()
    {
        await using var database = await CreateWithFacilityAsync();
        var grid = await database.Invoices.RegisterAsync(GridInvoice());
        var supply = await database.Invoices.RegisterAsync(SupplyInvoice());

        await database.RestartAsync();

        var stored = await database.Invoices.GetInvoicesAsync();
        Assert.Equal([supply.Id, grid.Id], stored.Select(review => review.Invoice.Id));
        var storedGrid = stored.Single(review => review.Invoice.Id == grid.Id).Invoice;
        Assert.Equal((808.00m, 25m, 202.00m, 1010.00m, 1200m), (storedGrid.TotalExVat, storedGrid.VatRate, storedGrid.VatTotal, storedGrid.TotalInclVat, storedGrid.BilledKwh));
        Assert.Equal((new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 16), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)),
            (storedGrid.InvoiceDate, storedGrid.DueDate, storedGrid.PeriodFrom, storedGrid.PeriodTo));
        Assert.Equal([256.00m, 88.00m, 350.00m, 114.00m], storedGrid.Lines.Select(line => line.Amount));
        Assert.Equal([0.32m, 0.22m, 350.00m, 0.095m], storedGrid.Lines.Select(line => line.UnitPrice!.Value));
        Assert.Equal([800m, 400m, 1m, 1200m], storedGrid.Lines.Select(line => line.Quantity!.Value));
        Assert.Equal([InvoiceLineUnit.Kwh, InvoiceLineUnit.Kwh, InvoiceLineUnit.Month, InvoiceLineUnit.Kwh], storedGrid.Lines.Select(line => line.Unit));
        Assert.Equal(1141.25m, stored.Single(review => review.Invoice.Id == supply.Id).Invoice.TotalInclVat);
        Assert.All(stored, review => Assert.Empty(review.Discrepancies));
    }

    [Fact]
    public async Task Amounts_AreStoredAsExactText_WithTheirDecimals()
    {
        await using var database = await CreateWithFacilityAsync();
        var line = new PowerInvoiceLineInput("Strøm", 0.01m, InvoiceLineKind.Energy, InvoiceCostType.Variable, 9_999_999.999999m, InvoiceLineUnit.Kwh, null, 0.000001m);
        var invoice = await database.Invoices.RegisterAsync(TotalOnly() with
        {
            TotalInclVat = 999_999_999.99m, BilledKwh = 0.000001m, Lines = [line], LineAmountBasis = LineAmountBasis.InclVat
        });

        Assert.Equal("text", await database.QueryTextAsync("SELECT typeof(TotalInclVat) FROM PowerInvoices"));
        Assert.Equal("text", await database.QueryTextAsync("SELECT typeof(UnitPrice) FROM PowerInvoiceLines"));
        var stored = (await database.Invoices.GetInvoiceAsync(invoice.Id))!.Invoice;
        Assert.Equal((999_999_999.99m, 0.000001m), (stored.TotalInclVat, stored.BilledKwh));
        Assert.Equal((9_999_999.999999m, 0.000001m, 0.01m), (stored.Lines[0].Quantity, stored.Lines[0].UnitPrice, stored.Lines[0].Amount));
    }

    [Fact]
    public async Task ACorrection_ReplacesTheLines_AndKeepsTheOldOnesInTheRevision()
    {
        await using var database = await CreateWithFacilityAsync();
        var invoice = await database.Invoices.RegisterAsync(GridInvoice());

        await database.Invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { DocumentReference = GridReference, Supplier = GridSupplier }, "Byttet til strømfakturaens linjer");

        Assert.Equal("2", await database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoiceLines"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoices"));
        var review = (await database.Invoices.GetInvoiceAsync(invoice.Id))!;
        Assert.Equal(["Strømforbruk", "Fast månedsbeløp"], review.Invoice.Lines.Select(line => line.Description));
        var before = Assert.Single(review.Revisions).ReadSnapshot();
        Assert.Equal(["Energiledd dag", "Energiledd natt/helg", "Kapasitetsledd", "Forbruksavgift"], before.Lines.Select(line => line.Description));
        Assert.Equal((1010.00m, 0.095m), (before.TotalInclVat, before.Lines[3].UnitPrice));
        Assert.Equal("Byttet til strømfakturaens linjer", review.Revisions[0].Reason);
    }

    [Fact]
    public async Task TheHistory_SurvivesARestart_AndBelongsToTheInvoice()
    {
        await using var database = await CreateWithFacilityAsync();
        var invoice = await database.Invoices.RegisterAsync(SupplyInvoice());
        var corrected = await database.Invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { Notes = "Endret" }, "Første");
        await database.Invoices.InvalidateAsync(invoice.Id, corrected.Revision, "Andre");

        await database.RestartAsync();

        var review = (await database.Invoices.GetInvoiceAsync(invoice.Id))!;
        Assert.Equal([InvoiceChangeKind.Corrected, InvoiceChangeKind.Invalidated], review.Revisions.Select(revision => revision.ChangeKind));
        Assert.Equal([1, 2], review.Revisions.Select(revision => revision.RevisionNumber));
        Assert.Equal((InvoiceStatus.Invalid, "Andre", 3), (review.Invoice.Status, review.Invoice.InvalidReason, review.Invoice.Revision));
        Assert.Equal("Endret", review.Revisions[1].ReadSnapshot().Notes);
    }

    // The rules the database holds itself

    [Fact]
    public async Task TheSameReferenceTwice_IsRefusedByTheDatabase_Too()
    {
        await using var database = await CreateWithFacilityAsync();
        await database.Invoices.RegisterAsync(SupplyInvoice());

        await ExpectConstraintFailureAsync(database,
            "INSERT INTO PowerInvoices (PublicId, ChargingFacilityId, Kind, Service, Supplier, SupplierKey, DocumentReference, ReferenceKey, InvoiceDate, TotalInclVat, LineAmountBasis, Status, Revision, CreatedAt, UpdatedAt, PeriodFrom, PeriodTo) "
            + "VALUES ('00000000-0000-0000-0000-000000000001', 1, 'Invoice', 'NotStated', 'x', 'TESTKRAFT AS', 'x', 'TEST-KRAFT-2026-011', '2026-12-03', '1', 'NotStated', 'Registered', 1, '2026-12-03 10:00:00', '2026-12-03 10:00:00', '2026-11-01', '2026-11-30')");
    }

    [Fact]
    public async Task TwoPeopleRegisteringTheSameInvoiceAtOnce_LeaveOneInvoice()
    {
        await using var database = await CreateWithFacilityAsync();

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Invoices.RegisterAsync(SupplyInvoice())),
            ProblemOfAsync(() => database.Invoices.RegisterAsync(SupplyInvoice())));

        Assert.Single(results, problem => problem == null);
        Assert.Single(results, problem => problem == PowerInvoiceProblem.Duplicate);
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoices"));
        Assert.Equal("2", await database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoiceLines"));
    }

    [Fact]
    public async Task TwoChangesFromTheSameScreen_LeaveOneChange_AndOneRefusal()
    {
        await using var database = await CreateWithFacilityAsync();
        var invoice = await database.Invoices.RegisterAsync(SupplyInvoice());

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { Notes = "Fane 1" }, "Fane 1")),
            ProblemOfAsync(() => database.Invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { Notes = "Fane 2" }, "Fane 2")));

        Assert.Single(results, problem => problem == null);
        Assert.Single(results, problem => problem == PowerInvoiceProblem.ChangedInTheMeantime);
        var review = (await database.Invoices.GetInvoiceAsync(invoice.Id))!;
        Assert.Equal((2, 1, 2), (review.Invoice.Revision, review.Revisions.Count, review.Invoice.Lines.Count));
    }

    [Fact]
    public async Task ACheckAndACorrectionAtOnce_NeverLeaveACheckedInvoiceThatWasChanged()
    {
        await using var database = await CreateWithFacilityAsync();
        var invoice = await database.Invoices.RegisterAsync(SupplyInvoice());

        var results = await Task.WhenAll(
            ProblemOfAsync(() => database.Invoices.MarkCheckedAsync(invoice.Id, invoice.Revision, null)),
            ProblemOfAsync(() => database.Invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { Notes = "Ny" }, "Endret")));

        Assert.Single(results, problem => problem == null);
        var review = (await database.Invoices.GetInvoiceAsync(invoice.Id))!;
        Assert.Equal(2, review.Invoice.Revision);
        Assert.Equal(review.Invoice.Status == InvoiceStatus.Checked, review.Invoice.Notes == null);
    }

    [Fact]
    public async Task ARegisteredInvoiceWithoutAPeriod_IsRefusedByTheDatabase_ButADraftIsNot()
    {
        await using var database = await CreateWithFacilityAsync();
        const string columns = "(PublicId, ChargingFacilityId, Kind, Service, Supplier, SupplierKey, DocumentReference, ReferenceKey, InvoiceDate, TotalInclVat, LineAmountBasis, Status, Revision, CreatedAt, UpdatedAt)";
        const string values = "'x', 'X', 'x', 'X', '2026-12-03', '1', 'NotStated', ";

        await ExpectConstraintFailureAsync(database,
            $"INSERT INTO PowerInvoices {columns} VALUES ('00000000-0000-0000-0000-000000000001', 1, 'Invoice', 'NotStated', {values}'Registered', 1, '2026-12-03 10:00:00', '2026-12-03 10:00:00')");
        await ExpectConstraintFailureAsync(database,
            $"INSERT INTO PowerInvoices {columns} VALUES ('00000000-0000-0000-0000-000000000002', 1, 'Invoice', 'NotStated', {values}'Checked', 1, '2026-12-03 10:00:00', '2026-12-03 10:00:00')");
        await database.ExecuteSqlAsync(
            $"INSERT INTO PowerInvoices {columns} VALUES ('00000000-0000-0000-0000-000000000003', 1, 'Invoice', 'NotStated', {values}'Draft', 1, '2026-12-03 10:00:00', '2026-12-03 10:00:00')");
        await ExpectConstraintFailureAsync(database,
            "INSERT INTO PowerInvoices (PublicId, ChargingFacilityId, Kind, Service, Supplier, SupplierKey, DocumentReference, ReferenceKey, InvoiceDate, TotalInclVat, LineAmountBasis, Status, Revision, CreatedAt, UpdatedAt, PeriodFrom) "
            + "VALUES ('00000000-0000-0000-0000-000000000004', 1, 'Invoice', 'NotStated', 'y', 'Y', 'y', 'Y', '2026-12-03', '1', 'NotStated', 'Draft', 1, '2026-12-03 10:00:00', '2026-12-03 10:00:00', '2026-11-01')");
    }

    [Fact]
    public async Task AnInvoiceWithLinesOrHistory_CanNeverBeRemoved()
    {
        await using var database = await CreateWithFacilityAsync();
        var invoice = await database.Invoices.RegisterAsync(SupplyInvoice());
        await database.Invoices.InvalidateAsync(invoice.Id, invoice.Revision, "Feil");

        await ExpectConstraintFailureAsync(database, "DELETE FROM PowerInvoiceLines WHERE 0; DELETE FROM PowerInvoices");
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoices"));
        Assert.Equal("2", await database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoiceLines"));
        Assert.Equal("1", await database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoiceRevisions"));
    }

    [Fact]
    public async Task ACorrectedInvoice_CannotBeRemoved_WhileACorrectionPointsToIt()
    {
        await using var database = await CreateWithFacilityAsync();
        var original = await database.Invoices.RegisterAsync(SupplyInvoice());
        await database.Invoices.RegisterAsync(CreditNote() with { CorrectsInvoiceId = original.Id });

        await ExpectConstraintFailureAsync(database, $"DELETE FROM PowerInvoices WHERE Id = {original.Id}");
    }

    [Fact]
    public async Task TheInvoiceTables_RefuseToHoldAReferenceToAMeterAReadingOrARound()
    {
        await using var database = await CreateWithFacilityAsync();

        var references = await database.QueryTextAsync(
            "SELECT group_concat(DISTINCT \"table\") FROM (SELECT p.\"table\" FROM pragma_foreign_key_list('PowerInvoices') p "
            + "UNION ALL SELECT p.\"table\" FROM pragma_foreign_key_list('PowerInvoiceLines') p "
            + "UNION ALL SELECT p.\"table\" FROM pragma_foreign_key_list('PowerInvoiceRevisions') p ORDER BY 1)");

        Assert.Equal("ChargingFacilities,PowerInvoices", references);
    }

    [Fact]
    public async Task RegisteringAndChangingInvoices_NeverChangeAMeterAReadingOrARound()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        var setup = await ChargingSetup.CreateAsync(database, 3, 3);
        var round = await database.Rounds.CreateRoundAsync(ChargingSetup.At(3), null);
        await database.Rounds.RegisterReadingAsync(round.Id, setup.MainMeter.Id, 1000m, null);
        await database.Charging.RegisterReadingAsync(setup.SubMeters[0].Id, new MeterReadingDetails { ReadAt = ChargingSetup.At(10), Kwh = 12.345678m });
        var before = await DatabaseDump.TakeAsync(database.DatabasePath, "PowerInvoices", "PowerInvoiceLines", "PowerInvoiceRevisions", "sqlite_sequence", "__EFMigrationsHistory");

        var grid = await database.Invoices.RegisterAsync(GridInvoice());
        var supply = await database.Invoices.RegisterAsync(SupplyInvoice());
        await database.Invoices.RegisterAsync(CreditNote());
        var corrected = await database.Invoices.CorrectAsync(grid.Id, grid.Revision, GridInvoice() with { BilledKwh = 1300m }, "Ny kWh");
        await database.Invoices.MarkCheckedAsync(corrected.Id, corrected.Revision, "Fiktiv Kontrollør");
        await database.Invoices.InvalidateAsync(supply.Id, supply.Revision, "Feil faktura");

        var after = await DatabaseDump.TakeAsync(database.DatabasePath, "PowerInvoices", "PowerInvoiceLines", "PowerInvoiceRevisions", "sqlite_sequence", "__EFMigrationsHistory");
        Assert.Equal(before, after);
        Assert.Contains("ReadingRounds", after);
        Assert.Contains("12.345678", after);
    }

    [Fact]
    public async Task TheKwhOfTwoInvoicesForTheSameEnergy_AreStoredSeparately_AndNeverAdded()
    {
        await using var database = await CreateWithFacilityAsync();
        await database.Invoices.RegisterAsync(GridInvoice());
        await database.Invoices.RegisterAsync(SupplyInvoice());

        var reviews = await database.Invoices.GetInvoicesAsync();

        Assert.Equal([1200m, 1200m], reviews.Select(review => review.Invoice.BilledKwh!.Value));
        Assert.All(reviews, review => Assert.DoesNotContain(InvoiceWarning.SimilarInvoice, review.Warnings));
        Assert.Equal(2, await CountAsync(database, "SELECT COUNT(*) FROM PowerInvoices WHERE BilledKwh = '1200.000000' OR BilledKwh = '1200.0' OR BilledKwh = '1200'"));
    }

    private static async Task<int> CountAsync(SqliteTestDatabase database, string sql) => int.Parse((await database.QueryTextAsync(sql))!);
}
