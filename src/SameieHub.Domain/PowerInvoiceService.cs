namespace SameieHub.Domain;

/// <summary>
/// Registers power invoices, corrects them and moves them between draft, registered, checked and invalid. Every change is
/// planned by <see cref="PowerInvoiceRules"/> from what is stored, inside the transaction that stores it. The service only
/// records what the documents state: it estimates nothing and divides nothing between housing units.
/// </summary>
public class PowerInvoiceService
{
    private readonly IPowerInvoiceRepository _repository;
    private readonly IChargingFacilityRepository _facilityRepository;
    private readonly TimeProvider _timeProvider;

    public PowerInvoiceService(IPowerInvoiceRepository repository, IChargingFacilityRepository facilityRepository, TimeProvider timeProvider)
    {
        _repository = repository;
        _facilityRepository = facilityRepository;
        _timeProvider = timeProvider;
    }

    /// <summary>All invoices, the latest invoice date first, and the latest registered first within a date.</summary>
    public async Task<IReadOnlyList<PowerInvoiceReview>> GetInvoicesAsync()
    {
        var register = await _repository.ReadAsync();
        var today = Today();

        return register.Invoices
            .OrderByDescending(invoice => invoice.InvoiceDate)
            .ThenByDescending(invoice => invoice.Id)
            .Select(invoice => PowerInvoiceRules.Review(register, invoice, today))
            .ToList();
    }

    public async Task<PowerInvoiceReview?> GetInvoiceAsync(int invoiceId)
    {
        var register = await _repository.ReadAsync();
        var invoice = register.Invoices.FirstOrDefault(existing => existing.Id == invoiceId);

        return invoice == null ? null : PowerInvoiceRules.Review(register, invoice, Today());
    }

    /// <exception cref="InvalidOperationException">No facility is set up.</exception>
    /// <exception cref="ArgumentException">A value is invalid (ParamName is the name of the field).</exception>
    /// <exception cref="PowerInvoiceException">The supplier and reference are registered already, or the corrected invoice is not registered.</exception>
    public async Task<PowerInvoice> RegisterAsync(PowerInvoiceInput input)
    {
        var facility = await _facilityRepository.GetAsync() ?? throw new InvalidOperationException("No charging facility is set up.");
        PowerInvoice? created = null;

        await _repository.SaveAsync(register =>
        {
            var plan = PowerInvoiceRules.PlanRegister(register, facility.Id, input, GetUtcNow());
            created = plan.Invoice;

            return plan;
        });

        return created!;
    }

    /// <summary>Replaces everything the invoice states. The earlier values are kept in its history with the reason.</summary>
    /// <exception cref="ArgumentException">A value or the reason is invalid.</exception>
    /// <exception cref="PowerInvoiceException">The change was refused. Nothing is stored.</exception>
    public async Task<PowerInvoice> CorrectAsync(int invoiceId, int expectedRevision, PowerInvoiceInput input, string reason)
    {
        PowerInvoice? corrected = null;

        await _repository.SaveAsync(register =>
        {
            var plan = PowerInvoiceRules.PlanCorrect(register, invoiceId, expectedRevision, input, reason, GetUtcNow());
            corrected = plan.Invoice;

            return plan;
        });

        return corrected!;
    }

    /// <param name="checkedBy">A name a person writes. Optional, because nobody signs in.</param>
    /// <exception cref="PowerInvoiceException">The invoice cannot be checked. Nothing is stored.</exception>
    public Task MarkCheckedAsync(int invoiceId, int expectedRevision, string? checkedBy)
    {
        return _repository.SaveAsync(register => PowerInvoiceRules.PlanCheck(register, invoiceId, expectedRevision, checkedBy, GetUtcNow()));
    }

    /// <exception cref="ArgumentException">The reason is missing (ParamName "Reason").</exception>
    /// <exception cref="PowerInvoiceException">The invoice cannot be made invalid. Nothing is stored.</exception>
    public Task InvalidateAsync(int invoiceId, int expectedRevision, string reason)
    {
        return _repository.SaveAsync(register => PowerInvoiceRules.PlanInvalidate(register, invoiceId, expectedRevision, reason, GetUtcNow()));
    }

    private DateTime GetUtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private DateOnly Today() => NorwegianTime.DateOf(_timeProvider.GetUtcNow());
}
