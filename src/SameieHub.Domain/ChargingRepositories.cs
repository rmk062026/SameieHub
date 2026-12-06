namespace SameieHub.Domain;

public interface IChargingFacilityRepository
{
    /// <summary>
    /// Stores the facility together with its main meter, or neither. <paramref name="createMainMeter"/> receives the
    /// Id of the stored facility and returns the main meter. When the task completes, the Ids have been assigned.
    /// </summary>
    /// <exception cref="ChargingFacilityAlreadyExistsException">A facility already exists. Nothing is stored.</exception>
    Task AddWithMainMeterAsync(ChargingFacility facility, Func<int, Meter> createMainMeter);

    /// <summary>The one charging facility, or null when none is set up.</summary>
    Task<ChargingFacility?> GetAsync();

    /// <summary>Stores a statement of the sub meter count. Statements are never changed or removed. The Id is assigned.</summary>
    Task AddSetupAsync(FacilitySetup setup);

    /// <summary>All statements of the sub meter count, oldest registered first.</summary>
    Task<IReadOnlyList<FacilitySetup>> GetSetupsAsync();
}

public interface IEvChargerRepository
{
    /// <summary>
    /// Stores the charger together with its sub meter, or neither, so a charger never exists without a meter.
    /// <paramref name="createSubMeter"/> receives the Id of the stored charger and returns its sub meter.
    /// When the task completes, the Ids have been assigned.
    /// </summary>
    /// <exception cref="EvChargerAlreadyExistsException">The housing unit already has a charger. Nothing is stored.</exception>
    Task AddWithSubMeterAsync(EvCharger charger, Func<int, Meter> createSubMeter);

    Task<EvCharger?> GetByIdAsync(int id);

    Task<EvCharger?> GetByHousingUnitIdAsync(int housingUnitId);

    Task<IReadOnlyList<EvCharger>> GetAllAsync();

    Task UpdateAsync(EvCharger charger);
}

public interface IMeterRepository
{
    /// <summary>Stores a new meter. When the task completes, <see cref="Meter.Id"/> has been assigned.</summary>
    Task AddAsync(Meter meter);

    Task<Meter?> GetByIdAsync(int id);

    Task<IReadOnlyList<Meter>> GetAllAsync();

    /// <summary>Stores the cabinet number of a meter, and nothing else, so a replacement made meanwhile is not undone.</summary>
    Task UpdateCabinetNumberAsync(Meter meter);
}

/// <summary>
/// Changes that involve several meter tables. Each method reads the register and stores the planned change in one database
/// transaction, so the plan is made from what is stored at that moment: either the whole change is stored, or nothing. An
/// exception thrown while planning stores nothing.
/// </summary>
public interface IMeterRegisterRepository
{
    Task<MeterRegister> ReadAsync();

    /// <summary>Stores both meters, the readings, the record of the replacement and the changed links.</summary>
    Task<MeterReplacement> ReplaceAsync(Func<MeterRegister, MeterReplacementPlan> plan);

    /// <summary>Stores the annulled replacement with its meters, deleted readings, revisions and links.</summary>
    Task AnnulAsync(Func<MeterRegister, MeterReplacementAnnulment> plan);

    /// <summary>Stores the serial number and installation time of a meter.</summary>
    Task SaveMeterAsync(Func<MeterRegister, Meter> plan);

    /// <summary>Stores a new link (Id 0) or a changed one. There is deliberately no way to remove a row.</summary>
    Task<MeterExternalId> SaveExternalIdAsync(Func<MeterRegister, MeterExternalId> plan);
}

public interface IMeterReadingRepository
{
    /// <summary>Stores a new reading. When the task completes, <see cref="MeterReading.Id"/> has been assigned.</summary>
    /// <exception cref="ArgumentException">The meter already has a reading at this time (ParamName "ReadAt").</exception>
    Task AddAsync(MeterReading reading);

    /// <summary>
    /// Stores all the readings, or none of them, in one database transaction. This is what makes a reading set
    /// for up to nine meters atomic.
    /// </summary>
    /// <remarks>The chronology is checked again in the same transaction, against what is stored at that moment.</remarks>
    /// <exception cref="ArgumentException">A meter already has a reading at this time (ParamName "ReadAt"). Nothing is stored.</exception>
    /// <exception cref="MeterReadingSequenceException">A value no longer fits the chronology. Nothing is stored.</exception>
    Task AddRangeAsync(IReadOnlyList<MeterReading> readings);

    /// <summary>The reading with the Id, also when it is deleted.</summary>
    Task<MeterReading?> GetByIdAsync(int id);

    /// <summary>The readings of one meter that are not deleted, in no particular order.</summary>
    Task<IReadOnlyList<MeterReading>> GetByMeterIdAsync(int meterId);

    /// <summary>The readings of all meters that are not deleted.</summary>
    Task<IReadOnlyList<MeterReading>> GetAllAsync();

    /// <summary>The deleted readings of one meter, in no particular order.</summary>
    Task<IReadOnlyList<MeterReading>> GetDeletedByMeterIdAsync(int meterId);

    /// <summary>The revisions of all readings of one meter, in no particular order.</summary>
    Task<IReadOnlyList<MeterReadingRevision>> GetRevisionsByMeterIdAsync(int meterId);

    /// <summary>
    /// Stores a changed reading together with the revision that describes the change, or neither. There is deliberately
    /// no way to remove a reading or a revision.
    /// </summary>
    /// <remarks>
    /// In the same transaction it is checked that the stored reading still is what the revision says it was before the
    /// change, and, unless the change is a deletion, that the reading fits the chronology as it is stored at that moment.
    /// </remarks>
    /// <exception cref="MeterReadingSequenceException">The value no longer fits the chronology. Nothing is stored.</exception>
    /// <exception cref="ArgumentException">Another reading of the meter has the same time (ParamName "ReadAt"). Nothing is stored.</exception>
    /// <exception cref="MeterReadingChangedException">The reading was changed in the meantime. Nothing is stored.</exception>
    Task SaveChangeAsync(MeterReading reading, MeterReadingRevision revision);
}
