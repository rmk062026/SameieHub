using SameieHub.Domain;
using SameieHub.Tests.Fakes;
using static SameieHub.Tests.Domain.PowerInvoiceExamples;

namespace SameieHub.Tests.Infrastructure;

/// <summary>
/// Two changes of power invoices at the same time, against a real temporary SQLite database. The second change is started
/// while the first one has read but not yet saved. It must wait for the first one and then be judged from what that one stored.
/// </summary>
public class PowerInvoiceConcurrencyTests : IAsyncLifetime
{
    private SqliteTestDatabase _database = null!;

    public async Task InitializeAsync()
    {
        _database = await SqliteTestDatabase.CreateAsync();
        await _database.Charging.SetUpFacilityAsync("Felles ladeanlegg");
    }

    public async Task DisposeAsync()
    {
        await _database.DisposeAsync();
    }

    private (PowerInvoiceService Service, InterruptingPowerInvoiceRepository Repository) CreateInterruptedService()
    {
        var repository = new InterruptingPowerInvoiceRepository(_database.InvoiceRepository);
        var service = new PowerInvoiceService(repository, _database.FacilityRepository, _database.Clock);

        return (service, repository);
    }

    private static async Task<PowerInvoiceProblem> RefusalOfTheOtherAsync(InterruptingPowerInvoiceRepository repository)
    {
        Assert.False(repository.OtherFinishedInTheGap, "The second change was saved between the first one's read and write.");

        return (await Assert.ThrowsAsync<PowerInvoiceException>(() => repository.Other)).Problem;
    }

    [Fact]
    public async Task ASecondCorrection_WaitsForTheFirst_IsRefused_AndOverwritesNeitherDataNorHistory()
    {
        var invoice = await _database.Invoices.RegisterAsync(SupplyInvoice());
        var (service, repository) = CreateInterruptedService();
        repository.InterruptAfterPlanning(() => _database.Invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { Notes = "Den andre" }, "Den andre"));

        await service.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { Notes = "Den første" }, "Den første");

        Assert.Equal(PowerInvoiceProblem.ChangedInTheMeantime, await RefusalOfTheOtherAsync(repository));
        var review = (await _database.Invoices.GetInvoiceAsync(invoice.Id))!;
        Assert.Equal(("Den første", 2, 2), (review.Invoice.Notes, review.Invoice.Revision, review.Invoice.Lines.Count));
        var revision = Assert.Single(review.Revisions);
        Assert.Equal("Den første", revision.Reason);
        Assert.Null(revision.ReadSnapshot().Notes);
    }

    [Fact]
    public async Task ACorrectionStartedDuringACheck_IsRefused_AndTheCheckStands()
    {
        var invoice = await _database.Invoices.RegisterAsync(SupplyInvoice());
        var (service, repository) = CreateInterruptedService();
        repository.InterruptAfterPlanning(() => _database.Invoices.CorrectAsync(invoice.Id, invoice.Revision, SupplyInvoice() with { Notes = "Ny" }, "Endret"));

        await service.MarkCheckedAsync(invoice.Id, invoice.Revision, null);

        Assert.Equal(PowerInvoiceProblem.ChangedInTheMeantime, await RefusalOfTheOtherAsync(repository));
        var review = (await _database.Invoices.GetInvoiceAsync(invoice.Id))!;
        Assert.Equal((InvoiceStatus.Checked, null), (review.Invoice.Status, review.Invoice.Notes));
        Assert.Empty(review.Revisions);
    }

    [Fact]
    public async Task ASecondRegistrationOfTheSameReference_IsRefusedAsADuplicate()
    {
        var (service, repository) = CreateInterruptedService();
        repository.InterruptAfterPlanning(() => _database.Invoices.RegisterAsync(SupplyInvoice()));

        await service.RegisterAsync(SupplyInvoice());

        Assert.Equal(PowerInvoiceProblem.Duplicate, await RefusalOfTheOtherAsync(repository));
        Assert.Equal("1", await _database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoices"));
        Assert.Equal("2", await _database.QueryTextAsync("SELECT COUNT(*) FROM PowerInvoiceLines"));
    }
}
