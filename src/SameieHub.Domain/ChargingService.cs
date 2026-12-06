namespace SameieHub.Domain;

/// <summary>
/// Sets up the charging facility, its chargers and meters, and registers and corrects meter readings.
/// All readings are entered by hand. Nothing here controls a charger or talks to an external system.
/// </summary>
public class ChargingService
{
    public const string MainMeterName = "Hovedmåler";

    private readonly IChargingFacilityRepository _facilityRepository;
    private readonly IEvChargerRepository _chargerRepository;
    private readonly IMeterRepository _meterRepository;
    private readonly IMeterReadingRepository _readingRepository;
    private readonly IHousingUnitRepository _housingUnitRepository;
    private readonly TimeProvider _timeProvider;

    public ChargingService(
        IChargingFacilityRepository facilityRepository,
        IEvChargerRepository chargerRepository,
        IMeterRepository meterRepository,
        IMeterReadingRepository readingRepository,
        IHousingUnitRepository housingUnitRepository,
        TimeProvider timeProvider)
    {
        _facilityRepository = facilityRepository;
        _chargerRepository = chargerRepository;
        _meterRepository = meterRepository;
        _readingRepository = readingRepository;
        _housingUnitRepository = housingUnitRepository;
        _timeProvider = timeProvider;
    }

    // Facility, chargers and meters

    /// <summary>Creates the one charging facility with its main meter.</summary>
    /// <exception cref="ChargingFacilityAlreadyExistsException">A facility is already set up.</exception>
    public async Task<ChargingFacility> SetUpFacilityAsync(string name)
    {
        if (await _facilityRepository.GetAsync() != null)
        {
            throw new ChargingFacilityAlreadyExistsException();
        }

        var facility = new ChargingFacility(name, null, GetUtcNow());

        // The facility and its main meter are stored together, or neither is.
        await _facilityRepository.AddWithMainMeterAsync(facility, facilityId => Meter.CreateMain(facilityId, MainMeterName, GetUtcNow()));

        return facility;
    }

    public Task<ChargingFacility?> GetFacilityAsync()
    {
        return _facilityRepository.GetAsync();
    }

    /// <summary>
    /// States how many places with a sub meter the facility has from a time. Earlier statements are kept as history; this one
    /// replaces them from <paramref name="validFrom"/>. The count is not compared with what is registered here: a difference is
    /// shown by the reconciliation and the facility overview.
    /// </summary>
    /// <param name="physicallyVerifiedAt">When the meters were counted at the facility, or null when they were not.</param>
    /// <exception cref="InvalidOperationException">No facility is set up.</exception>
    /// <exception cref="ArgumentException">
    /// A value is invalid (ParamName "ValidFrom", "SubMeterCount", "PhysicallyVerifiedAt" or "Reason").
    /// </exception>
    public async Task<FacilitySetup> RegisterFacilitySetupAsync(
        DateTime validFrom, int subMeterCount, DateTime? physicallyVerifiedAt, string reason)
    {
        var facility = await GetExistingFacilityAsync();
        var setup = new FacilitySetup(facility.Id, validFrom, subMeterCount, physicallyVerifiedAt, reason, GetUtcNow());

        await _facilityRepository.AddSetupAsync(setup);

        return setup;
    }

    /// <summary>All statements of the sub meter count, oldest registered first.</summary>
    public Task<IReadOnlyList<FacilitySetup>> GetFacilitySetupsAsync()
    {
        return _facilityRepository.GetSetupsAsync();
    }

    /// <summary>The structure of the facility now, with the stated count beside what is registered.</summary>
    public async Task<FacilityOverview> GetFacilityOverviewAsync()
    {
        var units = await _housingUnitRepository.GetAllAsync();
        var chargers = await _chargerRepository.GetAllAsync();
        var meters = await _meterRepository.GetAllAsync();
        var setups = await _facilityRepository.GetSetupsAsync();

        return FacilityOverview.Create(units, chargers, meters, setups, GetUtcNow());
    }

    /// <summary>Registers the charger of a housing unit and creates its sub meter in the given fuse cabinet (1 to 99).</summary>
    /// <exception cref="InvalidOperationException">No facility is set up.</exception>
    /// <exception cref="ArgumentException">
    /// A value is invalid, the cabinet is not from 1 to 99 (ParamName "CabinetNumber"), or the housing unit does not exist (ParamName "HousingUnitId").
    /// </exception>
    /// <exception cref="EvChargerAlreadyExistsException">The housing unit already has a charger.</exception>
    public async Task<EvCharger> RegisterChargerAsync(int housingUnitId, EvChargerDetails details, int cabinetNumber)
    {
        var facility = await GetExistingFacilityAsync();

        var housingUnit = await _housingUnitRepository.GetByIdAsync(housingUnitId);
        if (housingUnit == null)
        {
            throw new ArgumentException("The housing unit does not exist.", nameof(EvCharger.HousingUnitId));
        }

        if (await _chargerRepository.GetByHousingUnitIdAsync(housingUnitId) != null)
        {
            throw new EvChargerAlreadyExistsException(housingUnitId);
        }

        // Everything is validated before anything is stored.
        var charger = new EvCharger(facility.Id, housingUnitId, details, GetUtcNow());
        Meter.EnsureCabinetNumber(cabinetNumber);

        // The charger and its sub meter are stored together, or neither is.
        await _chargerRepository.AddWithSubMeterAsync(
            charger,
            chargerId => Meter.CreateSub(facility.Id, chargerId, $"Undermåler {housingUnit.Address}", cabinetNumber, GetUtcNow()));

        return charger;
    }

    public Task<EvCharger?> GetChargerAsync(int id)
    {
        return _chargerRepository.GetByIdAsync(id);
    }

    public Task<EvCharger?> GetChargerForHousingUnitAsync(int housingUnitId)
    {
        return _chargerRepository.GetByHousingUnitIdAsync(housingUnitId);
    }

    public Task<IReadOnlyList<EvCharger>> GetChargersAsync()
    {
        return _chargerRepository.GetAllAsync();
    }

    /// <exception cref="KeyNotFoundException">No charger has the given Id.</exception>
    public async Task UpdateChargerDetailsAsync(int id, EvChargerDetails details)
    {
        var charger = await GetExistingChargerAsync(id);

        charger.UpdateDetails(details, GetUtcNow());

        await _chargerRepository.UpdateAsync(charger);
    }

    /// <exception cref="KeyNotFoundException">No charger has the given Id.</exception>
    public async Task ChangeChargerStatusAsync(int id, ChargerStatus status)
    {
        var charger = await GetExistingChargerAsync(id);

        charger.ChangeStatus(status, GetUtcNow());

        await _chargerRepository.UpdateAsync(charger);
    }

    /// <summary>Corrects the fuse cabinet of a charger's sub meter.</summary>
    /// <exception cref="KeyNotFoundException">No charger or sub meter has the given Id.</exception>
    public async Task ChangeCabinetNumberAsync(int evChargerId, int cabinetNumber)
    {
        var subMeter = await GetSubMeterAsync(evChargerId);
        if (subMeter == null)
        {
            throw new KeyNotFoundException($"Charger {evChargerId} has no sub meter.");
        }

        subMeter.ChangeCabinetNumber(cabinetNumber);

        await _meterRepository.UpdateCabinetNumberAsync(subMeter);
    }

    public Task<IReadOnlyList<Meter>> GetMetersAsync()
    {
        return _meterRepository.GetAllAsync();
    }

    /// <summary>The main meter in service.</summary>
    public async Task<Meter?> GetMainMeterAsync()
    {
        var meters = await _meterRepository.GetAllAsync();

        return meters.FirstOrDefault(meter => meter.IsMain && meter.IsInService);
    }

    /// <summary>The sub meter in service of a charger.</summary>
    public async Task<Meter?> GetSubMeterAsync(int evChargerId)
    {
        var meters = await _meterRepository.GetAllAsync();

        return meters.FirstOrDefault(meter => meter.EvChargerId == evChargerId && meter.IsInService);
    }

    // Readings

    /// <summary>All readings of all meters that are not deleted, in no particular order. Used by overviews that look at every meter.</summary>
    public Task<IReadOnlyList<MeterReading>> GetAllReadingsAsync()
    {
        return _readingRepository.GetAllAsync();
    }

    /// <summary>The readings of a meter, in time order.</summary>
    public async Task<IReadOnlyList<MeterReading>> GetReadingsAsync(int meterId)
    {
        return MeterHistory.Sort(await _readingRepository.GetByMeterIdAsync(meterId));
    }

    /// <summary>
    /// Registers a reading. The first reading of a meter is its start value. Later readings must fit the
    /// chronology: not at the same time as another reading, and not lower than an earlier or higher than a later one.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No meter has the given Id.</exception>
    /// <exception cref="ArgumentException">
    /// A value is invalid, or the time is in the future or already has a reading (ParamName "ReadAt", "Kwh" or "Notes").
    /// A <see cref="MeterNotInServiceException"/> when the physical meter was not in service at the time.
    /// </exception>
    /// <exception cref="MeterReadingSequenceException">The value does not fit the chronology.</exception>
    public async Task<MeterReading> RegisterReadingAsync(int meterId, MeterReadingDetails details)
    {
        var meter = await GetExistingMeterAsync(meterId);

        var reading = new MeterReading(meterId, details, GetUtcNow());
        EnsureNotInTheFuture(reading.ReadAt);
        meter.EnsureInServiceAt(reading.ReadAt);
        MeterHistory.EnsureFits(await _readingRepository.GetByMeterIdAsync(meterId), reading.ReadAt, reading.Kwh);

        await _readingRepository.AddAsync(reading);

        return reading;
    }

    /// <summary>
    /// Registers the main meter and the sub meters read at the same time. Every value is checked first and
    /// nothing is stored if one is invalid. Meters without a value are left out and reported as not read,
    /// never stored as zero. At least one meter must have a value. A set can be completed later by registering
    /// the missing meters with the same time.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// A value is invalid, no meter has a value, the time is in the future or a meter already has a reading
    /// at this time (ParamName "ReadAt", "MainMeterKwh", "SubMeterKwh" or "Notes").
    /// </exception>
    /// <exception cref="MeterReadingSequenceException">A value does not fit the chronology of its meter.</exception>
    /// <exception cref="InvalidOperationException">No facility is set up.</exception>
    public async Task<ReadingSetResult> RegisterReadingSetAsync(MeterReadingSetDetails details)
    {
        await GetExistingFacilityAsync();

        var allMeters = (await _meterRepository.GetAllAsync()).OrderBy(meter => !meter.IsMain).ThenBy(meter => meter.Id).ToList();
        var valuesByMeterId = CollectValues(details, allMeters);
        if (valuesByMeterId.Count == 0)
        {
            throw new ArgumentException("At least one meter must have a value.", nameof(MeterReadingSetDetails.SubMeterKwh));
        }

        // The set covers the meters in service at the time. A meter given a value is included, so it is refused if it was not.
        var meters = allMeters.Where(meter => meter.WasInServiceAt(details.ReadAt) || valuesByMeterId.ContainsKey(meter.Id)).ToList();

        // Check everything before anything is stored.
        var now = GetUtcNow();
        var readingsBefore = new Dictionary<int, IReadOnlyList<MeterReading>>();
        var newReadings = new Dictionary<int, MeterReading>();

        foreach (var meter in meters)
        {
            readingsBefore[meter.Id] = await _readingRepository.GetByMeterIdAsync(meter.Id);

            if (valuesByMeterId.TryGetValue(meter.Id, out var kwh))
            {
                var reading = CreateReading(meter, details, kwh, now);
                EnsureNotInTheFuture(reading.ReadAt);
                meter.EnsureInServiceAt(reading.ReadAt);
                EnsureFitsForMeter(meter, readingsBefore[meter.Id], reading);
                newReadings[meter.Id] = reading;
            }
        }

        // One database transaction for all the readings in the set.
        await _readingRepository.AddRangeAsync(newReadings.Values.ToList());

        return await BuildReadingSetResultAsync(details.ReadAt, meters, readingsBefore, newReadings);
    }

    /// <summary>
    /// Corrects a reading, with the same checks as when registering. The values from before are kept as a revision.
    /// Nothing changes if a check fails, and no revision is made when no value is different.
    /// </summary>
    /// <param name="readingId">The reading to correct.</param>
    /// <param name="details">The corrected values.</param>
    /// <param name="reason">Why the reading is corrected.</param>
    /// <param name="seen">The values the user had in front of them. When given and no longer stored, nothing is changed.</param>
    /// <returns>False when no value was different, so nothing was stored.</returns>
    /// <exception cref="KeyNotFoundException">No reading that can be corrected has the given Id.</exception>
    /// <exception cref="ArgumentException">A value is invalid (ParamName "ReadAt", "Kwh", "Notes" or "Reason").</exception>
    /// <exception cref="MeterReadingSequenceException">The value does not fit the chronology.</exception>
    /// <exception cref="MeterReadingChangedException">The reading was changed in the meantime.</exception>
    public async Task<bool> CorrectReadingAsync(int readingId, MeterReadingDetails details, string reason, MeterReadingDetails? seen = null)
    {
        var reading = await GetActiveReadingAsync(readingId);
        EnsureAsSeen(reading, seen);

        // A copy is checked first, so the stored reading is untouched if a check fails.
        var candidate = new MeterReading(reading.MeterId, details, GetUtcNow());
        EnsureNotInTheFuture(candidate.ReadAt);

        var meters = await _meterRepository.GetAllAsync();
        var meter = meters.First(existing => existing.Id == reading.MeterId);
        meter.EnsureInServiceAt(candidate.ReadAt);
        if (candidate.ReadAt != reading.ReadAt && IsReplacementTime(meter, meters, reading.ReadAt))
        {
            throw new MeterReplacementTimeException();
        }

        var others = (await _readingRepository.GetByMeterIdAsync(reading.MeterId)).Where(other => other.Id != readingId);
        MeterHistory.EnsureFits(others, candidate.ReadAt, candidate.Kwh);

        var revision = await CaptureRevisionAsync(reading, MeterReadingChangeKind.Corrected, reason);
        if (!reading.Correct(details, revision.ChangedAt))
        {
            return false;
        }

        await _readingRepository.SaveChangeAsync(reading, revision);

        return true;
    }

    /// <summary>
    /// Takes a reading that should not count out of all calculations. It is kept in the history with the reason.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No reading that can be deleted has the given Id.</exception>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    /// <exception cref="MeterReadingChangedException">The reading was changed in the meantime.</exception>
    public async Task DeleteReadingAsync(int readingId, string reason, MeterReadingDetails? seen = null)
    {
        var reading = await GetActiveReadingAsync(readingId);
        EnsureAsSeen(reading, seen);

        var revision = await CaptureRevisionAsync(reading, MeterReadingChangeKind.Deleted, reason);
        reading.Delete(revision.ChangedAt);

        await _readingRepository.SaveChangeAsync(reading, revision);
    }

    /// <summary>Undoes a deletion, if the reading still fits among the readings that have been registered since.</summary>
    /// <exception cref="KeyNotFoundException">No reading has the given Id.</exception>
    /// <exception cref="InvalidOperationException">The reading is not deleted.</exception>
    /// <exception cref="ArgumentException">The reason is missing (ParamName "Reason"), or the time is taken (ParamName "ReadAt").</exception>
    /// <exception cref="MeterReadingSequenceException">The value no longer fits the chronology.</exception>
    /// <exception cref="MeterReadingChangedException">The reading was changed in the meantime.</exception>
    public async Task RestoreReadingAsync(int readingId, string reason, MeterReadingDetails? seen = null)
    {
        var reading = await _readingRepository.GetByIdAsync(readingId)
            ?? throw new KeyNotFoundException($"Reading {readingId} was not found.");
        if (!reading.IsDeleted)
        {
            throw new InvalidOperationException("The reading is not deleted.");
        }

        EnsureAsSeen(reading, seen);
        (await GetExistingMeterAsync(reading.MeterId)).EnsureInServiceAt(reading.ReadAt);
        MeterHistory.EnsureFits(await _readingRepository.GetByMeterIdAsync(reading.MeterId), reading.ReadAt, reading.Kwh);

        var revision = await CaptureRevisionAsync(reading, MeterReadingChangeKind.Restored, reason);
        reading.Restore(revision.ChangedAt);

        await _readingRepository.SaveChangeAsync(reading, revision);
    }

    /// <summary>The readings of a meter that have been corrected, deleted or restored, in the order of their read time.</summary>
    public async Task<IReadOnlyList<MeterReadingHistory>> GetReadingHistoryAsync(int meterId)
    {
        var revisions = await _readingRepository.GetRevisionsByMeterIdAsync(meterId);
        var readings = new List<MeterReading>(await _readingRepository.GetByMeterIdAsync(meterId));
        readings.AddRange(await _readingRepository.GetDeletedByMeterIdAsync(meterId));

        var history = new List<MeterReadingHistory>();
        foreach (var reading in MeterHistory.Sort(readings))
        {
            var changes = revisions
                .Where(revision => revision.ReadingId == reading.Id)
                .OrderBy(revision => revision.RevisionNumber)
                .ToList();

            if (changes.Count > 0)
            {
                history.Add(new MeterReadingHistory(reading, changes));
            }
        }

        return history;
    }

    // Reconciliation

    /// <summary>
    /// Compares the main meter with the sub meters in the latest period between two main meter readings.
    /// Null when the main meter has fewer than two readings.
    /// </summary>
    public async Task<ChargingReconciliation?> ReconcileLatestPeriodAsync()
    {
        var periods = await GetMainMeterPeriodsAsync();
        if (periods.Count == 0)
        {
            return null;
        }

        var latest = periods[^1];

        return await ReconcileAsync(latest.From, latest.To);
    }

    /// <summary>The periods between consecutive readings of the main meter, also across a replacement of it.</summary>
    public async Task<List<ReconciliationPeriod>> GetMainMeterPeriodsAsync()
    {
        var mainMeterIds = (await _meterRepository.GetAllAsync()).Where(meter => meter.IsMain).Select(meter => meter.Id).ToHashSet();
        var readings = await _readingRepository.GetAllAsync();

        return ChargingReconciler.MainMeterPeriods(readings.Where(reading => mainMeterIds.Contains(reading.MeterId)));
    }

    /// <summary>Compares the main meter with the sub meters between two times (UTC).</summary>
    public async Task<ChargingReconciliation> ReconcileAsync(DateTime from, DateTime to, TimeSpan? tolerance = null)
    {
        var meters = await _meterRepository.GetAllAsync();
        var chargers = await _chargerRepository.GetAllAsync();
        var readings = await _readingRepository.GetAllAsync();
        var setups = await _facilityRepository.GetSetupsAsync();

        return ChargingReconciler.Reconcile(meters, chargers, readings, setups, from, to, tolerance ?? MeterHistory.DefaultTolerance);
    }

    // Helpers

    private static Dictionary<int, decimal> CollectValues(MeterReadingSetDetails details, List<Meter> meters)
    {
        var values = new Dictionary<int, decimal>();

        // At the time of a main meter replacement two main meters qualify. The value is then for the new one.
        var main = meters.LastOrDefault(meter => meter.IsMain && meter.WasInServiceAt(details.ReadAt))
            ?? meters.LastOrDefault(meter => meter.IsMain && meter.IsInService);
        if (details.MainMeterKwh != null && main != null)
        {
            values[main.Id] = details.MainMeterKwh.Value;
        }

        foreach (var (meterId, kwh) in details.SubMeterKwh)
        {
            var meter = meters.FirstOrDefault(existing => existing.Id == meterId);
            if (meter == null || meter.IsMain)
            {
                throw new ArgumentException($"Meter {meterId} is not a sub meter of the facility.", nameof(MeterReadingSetDetails.SubMeterKwh));
            }

            if (kwh != null)
            {
                values[meterId] = kwh.Value;
            }
        }

        return values;
    }

    /// <summary>
    /// A reading is checked by <see cref="MeterReading"/>. Its "Kwh" error is renamed so the form can show it
    /// at the field of the main meter or of the sub meters.
    /// </summary>
    private static MeterReading CreateReading(Meter meter, MeterReadingSetDetails set, decimal kwh, DateTime now)
    {
        var details = new MeterReadingDetails { ReadAt = set.ReadAt, Kwh = kwh, Notes = set.Notes };

        try
        {
            return new MeterReading(meter.Id, details, now);
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(MeterReadingDetails.Kwh))
        {
            var field = meter.IsMain ? nameof(MeterReadingSetDetails.MainMeterKwh) : nameof(MeterReadingSetDetails.SubMeterKwh);

            throw new ArgumentException(exception.Message, field, exception);
        }
    }

    private async Task<ReadingSetResult> BuildReadingSetResultAsync(
        DateTime readAt,
        List<Meter> meters,
        Dictionary<int, IReadOnlyList<MeterReading>> readingsBefore,
        Dictionary<int, MeterReading> newReadings)
    {
        var lines = new List<ReadingSetLine>();
        var notRead = new List<Meter>();

        foreach (var meter in meters)
        {
            newReadings.TryGetValue(meter.Id, out var reading);
            var previous = readingsBefore[meter.Id].Where(existing => existing.ReadAt < readAt).OrderBy(existing => existing.ReadAt).LastOrDefault();

            lines.Add(new ReadingSetLine(meter, reading, previous));
            if (reading == null)
            {
                notRead.Add(meter);
            }
        }

        ChargingReconciliation? reconciliation = null;
        if (lines.Any(line => line.Meter.IsMain && line.WasRead))
        {
            // The earlier main reading can be of a main meter that has been replaced.
            var period = (await GetMainMeterPeriodsAsync()).FirstOrDefault(existing => existing.To == readAt);
            if (period != null)
            {
                reconciliation = await ReconcileAsync(period.From, period.To);
            }
        }

        return new ReadingSetResult { ReadAt = readAt, Lines = lines, MetersNotRead = notRead, Reconciliation = reconciliation };
    }

    private static void EnsureFitsForMeter(Meter meter, IReadOnlyList<MeterReading> existing, MeterReading reading)
    {
        try
        {
            MeterHistory.EnsureFits(existing, reading.ReadAt, reading.Kwh);
        }
        catch (MeterReadingSequenceException exception)
        {
            // The form can then show the message at the field of this meter.
            throw exception.ForMeter(meter.Id);
        }
    }

    /// <summary>True when the meter was replaced at the time, or replaced another meter then.</summary>
    private static bool IsReplacementTime(Meter meter, IReadOnlyList<Meter> meters, DateTime time)
    {
        if (meter.RetiredAt == time)
        {
            return true;
        }

        return meter.InstalledAt == time
            && meters.Any(other => other.Id != meter.Id && other.IsSamePlace(meter) && other.RetiredAt == time && !other.IsAnnulled);
    }

    private async Task<Meter> GetExistingMeterAsync(int meterId)
    {
        return await _meterRepository.GetByIdAsync(meterId)
            ?? throw new KeyNotFoundException($"Meter {meterId} was not found.");
    }

    private async Task<MeterReading> GetActiveReadingAsync(int readingId)
    {
        var reading = await _readingRepository.GetByIdAsync(readingId);
        if (reading == null || reading.IsDeleted)
        {
            throw new KeyNotFoundException($"Reading {readingId} was not found.");
        }

        return reading;
    }

    private static void EnsureAsSeen(MeterReading reading, MeterReadingDetails? seen)
    {
        if (seen != null && reading.ToDetails() != seen)
        {
            throw new MeterReadingChangedException();
        }
    }

    private async Task<MeterReadingRevision> CaptureRevisionAsync(MeterReading reading, MeterReadingChangeKind changeKind, string reason)
    {
        var revisions = await _readingRepository.GetRevisionsByMeterIdAsync(reading.MeterId);
        var number = revisions.Count(revision => revision.ReadingId == reading.Id) + 1;

        return MeterReadingRevision.Capture(reading, number, changeKind, reason, GetUtcNow());
    }

    private void EnsureNotInTheFuture(DateTime readAt)
    {
        if (readAt > GetUtcNow())
        {
            throw new ArgumentException("A reading cannot be in the future.", nameof(MeterReadingDetails.ReadAt));
        }
    }

    private async Task<ChargingFacility> GetExistingFacilityAsync()
    {
        var facility = await _facilityRepository.GetAsync();
        if (facility == null)
        {
            throw new InvalidOperationException("No charging facility is set up.");
        }

        return facility;
    }

    private async Task<EvCharger> GetExistingChargerAsync(int id)
    {
        var charger = await _chargerRepository.GetByIdAsync(id);
        if (charger == null)
        {
            throw new KeyNotFoundException($"Charger {id} was not found.");
        }

        return charger;
    }

    private DateTime GetUtcNow()
    {
        return _timeProvider.GetUtcNow().UtcDateTime;
    }
}
