using SameieHub.Domain;

namespace SameieHub.Tests.Fakes;

public class FakeChargingFacilityRepository : IChargingFacilityRepository
{
    private readonly FakeMeterRepository _meters;
    private readonly List<FacilitySetup> _setups = [];
    private ChargingFacility? _facility;

    public FakeChargingFacilityRepository(FakeMeterRepository meters)
    {
        _meters = meters;
    }

    public async Task AddWithMainMeterAsync(ChargingFacility facility, Func<int, Meter> createMainMeter)
    {
        facility.AssignId(1);

        await _meters.AddAsync(createMainMeter(facility.Id));
        _facility = facility;
    }

    public Task<ChargingFacility?> GetAsync()
    {
        return Task.FromResult(_facility);
    }

    public Task AddSetupAsync(FacilitySetup setup)
    {
        setup.AssignId(_setups.Count + 1);
        _setups.Add(setup);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FacilitySetup>> GetSetupsAsync()
    {
        return Task.FromResult<IReadOnlyList<FacilitySetup>>(_setups.ToList());
    }
}

public class FakeEvChargerRepository : IEvChargerRepository
{
    private readonly FakeMeterRepository _meters;
    private readonly Dictionary<int, EvCharger> _chargers = [];
    private int _nextId = 1;

    public FakeEvChargerRepository(FakeMeterRepository meters)
    {
        _meters = meters;
    }

    /// <summary>Simulates a database failure while the charger and its meter are stored. Nothing is stored then.</summary>
    public bool FailOnAdd { get; set; }

    public async Task AddWithSubMeterAsync(EvCharger charger, Func<int, Meter> createSubMeter)
    {
        if (_chargers.Values.Any(existing => existing.HousingUnitId == charger.HousingUnitId))
        {
            throw new EvChargerAlreadyExistsException(charger.HousingUnitId);
        }

        if (FailOnAdd)
        {
            throw new IOException("The database is unavailable.");
        }

        charger.AssignId(_nextId++);
        await _meters.AddAsync(createSubMeter(charger.Id));
        _chargers[charger.Id] = charger;
    }

    public Task<EvCharger?> GetByIdAsync(int id)
    {
        _chargers.TryGetValue(id, out var charger);

        return Task.FromResult(charger);
    }

    public Task<EvCharger?> GetByHousingUnitIdAsync(int housingUnitId)
    {
        return Task.FromResult(_chargers.Values.FirstOrDefault(charger => charger.HousingUnitId == housingUnitId));
    }

    public Task<IReadOnlyList<EvCharger>> GetAllAsync()
    {
        IReadOnlyList<EvCharger> chargers = _chargers.Values.OrderBy(charger => charger.Id).ToList();

        return Task.FromResult(chargers);
    }

    public Task UpdateAsync(EvCharger charger)
    {
        return Task.CompletedTask;
    }
}

public class FakeMeterRepository : IMeterRepository
{
    private readonly Dictionary<int, Meter> _meters = [];
    private int _nextId = 1;

    public Task AddAsync(Meter meter)
    {
        meter.AssignId(_nextId++);
        _meters[meter.Id] = meter;

        return Task.CompletedTask;
    }

    public Task<Meter?> GetByIdAsync(int id)
    {
        _meters.TryGetValue(id, out var meter);

        return Task.FromResult(meter);
    }

    public Task<IReadOnlyList<Meter>> GetAllAsync()
    {
        IReadOnlyList<Meter> meters = _meters.Values.OrderBy(meter => meter.Id).ToList();

        return Task.FromResult(meters);
    }

    public Task UpdateCabinetNumberAsync(Meter meter)
    {
        return Task.CompletedTask;
    }
}

public class FakeMeterReadingRepository : IMeterReadingRepository
{
    private readonly Dictionary<int, MeterReading> _readings = [];
    private readonly List<MeterReadingRevision> _revisions = [];
    private int _nextId = 1;

    /// <summary>Simulates a database failure when a set of readings is stored. Nothing is stored then.</summary>
    public bool FailOnAddRange { get; set; }

    public Task AddRangeAsync(IReadOnlyList<MeterReading> readings)
    {
        if (FailOnAddRange)
        {
            throw new IOException("The database is unavailable.");
        }

        foreach (var reading in readings)
        {
            reading.AssignId(_nextId++);
            _readings[reading.Id] = reading;
        }

        return Task.CompletedTask;
    }

    public Task AddAsync(MeterReading reading)
    {
        reading.AssignId(_nextId++);
        _readings[reading.Id] = reading;

        return Task.CompletedTask;
    }

    public Task<MeterReading?> GetByIdAsync(int id)
    {
        _readings.TryGetValue(id, out var reading);

        return Task.FromResult(reading);
    }

    public Task<IReadOnlyList<MeterReading>> GetByMeterIdAsync(int meterId)
    {
        IReadOnlyList<MeterReading> readings = _readings.Values.Where(reading => reading.MeterId == meterId && !reading.IsDeleted).ToList();

        return Task.FromResult(readings);
    }

    /// <summary>Simulates a database failure when readings are read.</summary>
    public bool FailOnRead { get; set; }

    public Task<IReadOnlyList<MeterReading>> GetAllAsync()
    {
        if (FailOnRead)
        {
            throw new IOException("The database is unavailable.");
        }

        IReadOnlyList<MeterReading> readings = _readings.Values.Where(reading => !reading.IsDeleted).ToList();

        return Task.FromResult(readings);
    }

    public Task<IReadOnlyList<MeterReading>> GetDeletedByMeterIdAsync(int meterId)
    {
        IReadOnlyList<MeterReading> readings = _readings.Values.Where(reading => reading.MeterId == meterId && reading.IsDeleted).ToList();

        return Task.FromResult(readings);
    }

    public Task<IReadOnlyList<MeterReadingRevision>> GetRevisionsByMeterIdAsync(int meterId)
    {
        IReadOnlyList<MeterReadingRevision> revisions = _revisions.Where(revision => revision.MeterId == meterId).ToList();

        return Task.FromResult(revisions);
    }

    /// <summary>Every stored reading, also the deleted ones, as the reading round register needs them.</summary>
    public IReadOnlyList<MeterReading> Everything() => _readings.Values.OrderBy(reading => reading.Id).ToList();

    public IReadOnlyList<MeterReadingRevision> EveryRevision() => _revisions.ToList();

    public Task SaveChangeAsync(MeterReading reading, MeterReadingRevision revision)
    {
        revision.AssignId(_revisions.Count + 1);
        _revisions.Add(revision);

        return Task.CompletedTask;
    }
}
