namespace SameieHub.Domain;

public enum MeterKind
{
    /// <summary>The common main meter of the whole charging facility.</summary>
    Main = 1,

    /// <summary>The sub meter of one charger. Also called a "minusmåler".</summary>
    Sub = 2
}

/// <summary>
/// One physical meter in the charging facility: a main meter, or a sub meter of one charger. Both kinds have readings
/// and follow the same rules (see <see cref="MeterHistory"/>).
/// <para>
/// The place a meter measures (the main meter of the facility, or the sub meter of a charger) outlives the meter: when a
/// meter is replaced, the new physical meter is a new <see cref="Meter"/> at the same place, and the old one is retired.
/// Readings always stay with the physical meter they were read from.
/// </para>
/// </summary>
public class Meter
{
    public const int MaxNameLength = 100;
    public const int MaxNotesLength = 500;
    public const int MaxSerialNumberLength = 50;

    /// <summary>The sub meters sit in fuse cabinets, numbered from 1. A cabinet exists as long as a meter sits in it.</summary>
    public const int MinCabinetNumber = 1;

    public const int MaxCabinetNumber = 99;

    public int Id { get; private set; }

    /// <summary>Identifies the meter outside this database. It never changes.</summary>
    public Guid PublicId { get; private set; }

    /// <summary>The fuse cabinet the sub meter sits in. Null for the main meter.</summary>
    public int? CabinetNumber { get; private set; }

    public int ChargingFacilityId { get; private set; }

    public MeterKind Kind { get; private set; }

    /// <summary>Set for a sub meter. Null for the main meter.</summary>
    public int? EvChargerId { get; private set; }

    /// <summary>A label shown to the user, for example "Hovedmåler" or "Undermåler L3".</summary>
    public string Name { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>The number printed on the physical meter. Null when it is not known.</summary>
    public string? SerialNumber { get; private set; }

    /// <summary>UTC. When the physical meter was put in service. Null when it is not known.</summary>
    public DateTime? InstalledAt { get; private set; }

    /// <summary>UTC. When the physical meter was taken out of service. Null while it is in service.</summary>
    public DateTime? RetiredAt { get; private set; }

    public bool IsMain => Kind == MeterKind.Main;

    public bool IsInService => RetiredAt == null;

    /// <summary>
    /// True for the new meter of a replacement that has been annulled: it was registered by mistake and was never in
    /// service, so its period of service is empty.
    /// </summary>
    public bool IsAnnulled => RetiredAt != null && InstalledAt == RetiredAt;

    // Used by EF Core when it reads a meter from the database.
    private Meter()
    {
    }

    private Meter(int chargingFacilityId, MeterKind kind, int? evChargerId, int? cabinetNumber, string name, string? notes, DateTime createdAt)
    {
        TextRules.EnsurePositiveId(chargingFacilityId, nameof(chargingFacilityId));
        TextRules.EnsureUtc(createdAt, nameof(createdAt));

        PublicId = Guid.NewGuid();
        ChargingFacilityId = chargingFacilityId;
        Kind = kind;
        EvChargerId = evChargerId;
        CabinetNumber = cabinetNumber;
        Name = TextRules.NormalizeRequired(name, MaxNameLength, nameof(Name));
        Notes = TextRules.NormalizeOptional(notes, MaxNotesLength, nameof(Notes));
        CreatedAt = createdAt;
    }

    public static Meter CreateMain(int chargingFacilityId, string name, DateTime createdAt)
    {
        return new Meter(chargingFacilityId, MeterKind.Main, null, null, name, null, createdAt);
    }

    /// <exception cref="ArgumentException">The cabinet number is not from 1 to 99 (ParamName "CabinetNumber").</exception>
    public static Meter CreateSub(int chargingFacilityId, int evChargerId, string name, int cabinetNumber, DateTime createdAt)
    {
        TextRules.EnsurePositiveId(evChargerId, nameof(evChargerId));
        EnsureCabinetNumber(cabinetNumber);

        return new Meter(chargingFacilityId, MeterKind.Sub, evChargerId, cabinetNumber, name, null, createdAt);
    }

    /// <summary>True when both meters measure the same place: the main meter, or the sub meter of the same charger.</summary>
    public bool IsSamePlace(Meter other)
    {
        return ChargingFacilityId == other.ChargingFacilityId && Kind == other.Kind && EvChargerId == other.EvChargerId;
    }

    /// <summary>True when a reading at this time can be a reading of this physical meter. The ends are included.</summary>
    public bool WasInServiceAt(DateTime time)
    {
        return !IsAnnulled
            && (InstalledAt == null || time >= InstalledAt)
            && (RetiredAt == null || time <= RetiredAt);
    }

    /// <exception cref="MeterNotInServiceException">The meter was not in service at the time.</exception>
    public void EnsureInServiceAt(DateTime time)
    {
        if (!WasInServiceAt(time))
        {
            throw new MeterNotInServiceException(this);
        }
    }

    /// <summary>
    /// The new physical meter that takes over the place of <paramref name="old"/> from the time of the replacement.
    /// It gets its own <see cref="PublicId"/>. The old meter is not changed here (see <see cref="Retire"/>).
    /// </summary>
    public static Meter CreateReplacement(Meter old, string? serialNumber, DateTime installedAt, DateTime createdAt)
    {
        TextRules.EnsureUtc(installedAt, nameof(installedAt));

        var meter = new Meter(old.ChargingFacilityId, old.Kind, old.EvChargerId, old.CabinetNumber, old.Name, null, createdAt)
        {
            InstalledAt = installedAt
        };
        meter.SerialNumber = NormalizeSerialNumber(serialNumber);

        return meter;
    }

    /// <summary>Takes the meter out of service.</summary>
    /// <exception cref="InvalidOperationException">The meter is already out of service.</exception>
    /// <exception cref="ArgumentException">The time is not after the installation (ParamName "RetiredAt").</exception>
    public void Retire(DateTime retiredAt)
    {
        TextRules.EnsureUtc(retiredAt, nameof(RetiredAt));
        EnsureIsInService();

        if (InstalledAt != null && retiredAt <= InstalledAt)
        {
            throw new ArgumentException("A meter cannot be retired before or when it was installed.", nameof(RetiredAt));
        }

        RetiredAt = retiredAt;
    }

    /// <summary>Undoes a retirement, when the replacement that caused it is annulled.</summary>
    /// <exception cref="InvalidOperationException">The meter is in service, or its own installation is annulled.</exception>
    public void ReturnToService()
    {
        if (IsInService || IsAnnulled)
        {
            throw new InvalidOperationException("Only a retired meter can be returned to service.");
        }

        RetiredAt = null;
    }

    /// <summary>Marks the new meter of an annulled replacement as never having been in service.</summary>
    /// <exception cref="InvalidOperationException">The meter is out of service, or has no installation time.</exception>
    public void AnnulInstallation()
    {
        EnsureIsInService();

        if (InstalledAt == null)
        {
            throw new InvalidOperationException("The meter has no installation that can be annulled.");
        }

        RetiredAt = InstalledAt;
    }

    /// <summary>
    /// Records or corrects what is known about the physical meter. Null means unknown. Whether the installation time
    /// fits the readings, and whether another meter in service has the serial number, is checked by
    /// <see cref="MeterRegisterRules"/>.
    /// </summary>
    /// <exception cref="ArgumentException">A value is invalid (ParamName "SerialNumber" or "InstalledAt").</exception>
    public void ChangePhysicalDetails(string? serialNumber, DateTime? installedAt)
    {
        var serial = NormalizeSerialNumber(serialNumber);
        if (installedAt != null)
        {
            TextRules.EnsureUtc(installedAt.Value, nameof(InstalledAt));
            var changed = installedAt != InstalledAt;
            if (changed && (installedAt < MeterReading.MinReadAt || (RetiredAt != null && installedAt >= RetiredAt)))
            {
                throw new ArgumentException("The installation time is not possible for this meter.", nameof(InstalledAt));
            }
        }

        SerialNumber = serial;
        InstalledAt = installedAt;
    }

    /// <summary>Trims a serial number. Blank text means unknown.</summary>
    /// <exception cref="ArgumentException">The text is too long (ParamName "SerialNumber").</exception>
    public static string? NormalizeSerialNumber(string? serialNumber)
    {
        return TextRules.NormalizeOptional(serialNumber, MaxSerialNumberLength, nameof(SerialNumber));
    }

    /// <summary>Serial numbers are compared without regard to upper and lower case. An unknown number matches nothing.</summary>
    public bool HasSerialNumber(string? serialNumber)
    {
        return serialNumber != null && string.Equals(SerialNumber, serialNumber, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Corrects the cabinet of a sub meter that was registered wrongly. The main meter has no cabinet.</summary>
    public void ChangeCabinetNumber(int cabinetNumber)
    {
        if (IsMain)
        {
            throw new InvalidOperationException("The main meter has no cabinet number.");
        }

        EnsureCabinetNumber(cabinetNumber);
        CabinetNumber = cabinetNumber;
    }

    /// <exception cref="ArgumentException">The cabinet number is not from 1 to 99 (ParamName "CabinetNumber").</exception>
    public static void EnsureCabinetNumber(int cabinetNumber)
    {
        if (cabinetNumber < MinCabinetNumber || cabinetNumber > MaxCabinetNumber)
        {
            throw new ArgumentException(
                $"CabinetNumber must be between {MinCabinetNumber} and {MaxCabinetNumber}.", nameof(CabinetNumber));
        }
    }

    private void EnsureIsInService()
    {
        if (!IsInService)
        {
            throw new InvalidOperationException("The meter is out of service.");
        }
    }

    /// <summary>Called by a repository when the meter is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The meter already has an Id.");
        }

        Id = id;
    }
}
