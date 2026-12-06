namespace SameieHub.Domain;

/// <summary>
/// Creates reading rounds, registers readings in them and finishes or cancels them. Every change is planned by
/// <see cref="ReadingRoundRules"/> from what is stored, inside the transaction that stores it. A round only ever moves from
/// <see cref="ReadingRoundStatus.Draft"/> to <see cref="ReadingRoundStatus.Completed"/> or <see cref="ReadingRoundStatus.Cancelled"/>.
/// </summary>
public class ReadingRoundService
{
    private readonly IReadingRoundRepository _repository;
    private readonly IChargingFacilityRepository _facilityRepository;
    private readonly TimeProvider _timeProvider;

    public ReadingRoundService(IReadingRoundRepository repository, IChargingFacilityRepository facilityRepository, TimeProvider timeProvider)
    {
        _repository = repository;
        _facilityRepository = facilityRepository;
        _timeProvider = timeProvider;
    }

    /// <summary>All rounds, the latest time first.</summary>
    public async Task<IReadOnlyList<ReadingRoundOverview>> GetRoundsAsync()
    {
        var register = await _repository.ReadAsync();

        return register.Rounds
            .OrderByDescending(round => round.ReadAt)
            .ThenByDescending(round => round.Id)
            .Select(round => ReadingRoundRules.Review(register, round))
            .ToList();
    }

    /// <summary>The round with the public Id, or null.</summary>
    public async Task<ReadingRoundOverview?> GetRoundAsync(Guid publicId)
    {
        var register = await _repository.ReadAsync();
        var round = register.Rounds.FirstOrDefault(existing => existing.PublicId == publicId);

        return round == null ? null : ReadingRoundRules.Review(register, round);
    }

    /// <summary>
    /// Opens a round for the time. Readings that were registered earlier at exactly that time for an expected meter become part
    /// of it, with their Ids and history unchanged.
    /// </summary>
    /// <exception cref="InvalidOperationException">No facility is set up.</exception>
    /// <exception cref="ArgumentException">A value is invalid (ParamName "ReadAt" or "Notes").</exception>
    /// <exception cref="ReadingRoundException">Another round is open, or a round already has the time.</exception>
    public async Task<ReadingRound> CreateRoundAsync(DateTime readAt, string? notes)
    {
        var facility = await _facilityRepository.GetAsync() ?? throw new InvalidOperationException("No charging facility is set up.");
        ReadingRound? created = null;

        await _repository.SaveAsync(register =>
        {
            var plan = ReadingRoundRules.PlanCreate(register, facility.Id, readAt, notes, GetUtcNow());
            created = plan.Round;

            return plan;
        });

        return created!;
    }

    /// <summary>Registers the reading of an expected meter in a draft, at the time of the round. 0 is a reading like any other.</summary>
    /// <exception cref="KeyNotFoundException">No round has the Id.</exception>
    /// <exception cref="ArgumentException">The value is invalid (ParamName "Kwh" or "Notes").</exception>
    /// <exception cref="ReadingRoundException">The round is not a draft, the meter is not expected, or it is already read.</exception>
    /// <exception cref="MeterReadingSequenceException">The value does not fit the chronology of the meter.</exception>
    public async Task<MeterReading> RegisterReadingAsync(int roundId, int meterId, decimal kwh, string? notes)
    {
        MeterReading? registered = null;

        await _repository.SaveAsync(register =>
        {
            var details = new MeterReadingDetails { ReadAt = register.RoundWithId(roundId).ReadAt, Kwh = kwh, Notes = notes };
            var plan = ReadingRoundRules.PlanRegisterReading(register, roundId, meterId, details, GetUtcNow());
            registered = plan.NewReading;

            return plan;
        });

        return registered!;
    }

    /// <summary>Makes a reading that was registered outside the round, at its time, part of it.</summary>
    /// <exception cref="ReadingRoundException">The round is not a draft, or the reading cannot be linked.</exception>
    public Task LinkReadingAsync(int roundId, int readingId)
    {
        return _repository.SaveAsync(register => ReadingRoundRules.PlanLinkReading(register, roundId, readingId, GetUtcNow()));
    }

    /// <summary>
    /// Confirms that the values were checked against the meters. Any later change of a reading in the draft takes the
    /// confirmation away.
    /// </summary>
    /// <param name="expectedRevision">The <see cref="ReadingRound.Revision"/> the user saw.</param>
    /// <exception cref="ReadingRoundException">The round is out of date, not a draft, or not fully read.</exception>
    public Task MarkCheckedAsync(int roundId, int expectedRevision)
    {
        return _repository.SaveAsync(register => ReadingRoundRules.PlanMarkChecked(register, roundId, expectedRevision, GetUtcNow()));
    }

    /// <summary>Completes a draft when every expected reading is registered and the values are checked.</summary>
    /// <exception cref="ReadingRoundException">The round is out of date, not a draft, or something stops it.</exception>
    public Task CompleteAsync(int roundId, int expectedRevision)
    {
        return _repository.SaveAsync(register => ReadingRoundRules.PlanComplete(register, roundId, expectedRevision, GetUtcNow()));
    }

    /// <summary>Cancels a draft. Its readings are taken out of all calculations, with the reason kept in their history.</summary>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    /// <exception cref="ReadingRoundException">The round is out of date or not a draft.</exception>
    public Task CancelAsync(int roundId, int expectedRevision, string reason)
    {
        return _repository.SaveAsync(register => ReadingRoundRules.PlanCancel(register, roundId, expectedRevision, reason, GetUtcNow()));
    }

    private DateTime GetUtcNow()
    {
        return _timeProvider.GetUtcNow().UtcDateTime;
    }
}
