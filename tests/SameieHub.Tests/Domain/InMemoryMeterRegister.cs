using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

/// <summary>Made-up meters held in lists, where the planned changes of <see cref="MeterRegisterRules"/> can be carried out.</summary>
internal sealed class InMemoryMeterRegister
{
    public static readonly DateTime Created = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private int _nextReadingId = 1;
    private int _nextReplacementId = 1;
    private int _nextLinkId = 1;

    public List<Meter> Meters { get; } = [];

    public List<EvCharger> Chargers { get; } = [];

    public List<MeterReading> Readings { get; } = [];

    public List<MeterReadingRevision> Revisions { get; } = [];

    public List<MeterReplacement> Replacements { get; } = [];

    public List<MeterExternalId> ExternalIds { get; } = [];

    public Meter AddMainMeter()
    {
        return Add(Meter.CreateMain(1, "Hovedmåler", Created));
    }

    public Meter AddSubMeter(int unitId)
    {
        var charger = new EvCharger(1, unitId, new EvChargerDetails { ChargerNumber = $"L{unitId}" }, Created);
        charger.AssignId(Chargers.Count + 1);
        Chargers.Add(charger);

        return Add(Meter.CreateSub(1, charger.Id, $"Undermåler L{unitId}", unitId <= 4 ? 1 : 2, Created));
    }

    public MeterReading Read(Meter meter, DateTime readAt, decimal kwh)
    {
        var reading = new MeterReading(meter.Id, new MeterReadingDetails { ReadAt = readAt, Kwh = kwh }, Created);

        return Add(reading);
    }

    public MeterRegister Snapshot()
    {
        return new MeterRegister(
            Meters.ToList(), Readings.Where(reading => !reading.IsDeleted).ToList(), Revisions.ToList(), Replacements.ToList(), ExternalIds.ToList());
    }

    /// <summary>Replaces a meter and returns the new one.</summary>
    public Meter Replace(Meter old, DateTime replacedAt, decimal? oldEnd, decimal? newStart, string? serial = null)
    {
        var plan = MeterRegisterRules.PlanReplacement(Snapshot(), old.Id, Details(replacedAt, oldEnd, newStart, serial), Now);

        Add(plan.NewMeter);
        if (plan.EndReading != null)
        {
            Add(plan.EndReading);
        }

        var startReading = plan.CreateStartReading();
        if (startReading != null)
        {
            Add(startReading);
        }

        var replacement = plan.CreateRecord(startReading);
        replacement.AssignId(_nextReplacementId++);
        Replacements.Add(replacement);

        var (_, added) = plan.MoveLinks();
        foreach (var link in added)
        {
            Add(link);
        }

        return plan.NewMeter;
    }

    public void Annul(string reason = "Registrert på feil måler")
    {
        var change = MeterRegisterRules.PlanAnnulment(Snapshot(), Replacements[^1].Id, reason, Now);
        Revisions.AddRange(change.DeletedReadings.Select(deleted => deleted.Revision));
    }

    public MeterExternalId Link(Meter meter, Guid externalId, DateTime from, DateTime? to = null, string source = "Ladeavlesning")
    {
        return Add(MeterRegisterRules.PlanLink(Snapshot(), meter.Id, source, externalId, from, to, Now));
    }

    public static MeterReplacementDetails Details(DateTime replacedAt, decimal? oldEnd, decimal? newStart, string? serial = null)
    {
        return new MeterReplacementDetails
        {
            ReplacedAt = replacedAt,
            Reason = "Måleren var defekt",
            NewSerialNumber = serial,
            OldEndKwh = oldEnd,
            OldEndNotRead = oldEnd == null,
            NewStartKwh = newStart,
            NewStartNotRead = newStart == null
        };
    }

    private Meter Add(Meter meter)
    {
        meter.AssignId(Meters.Count + 1);
        Meters.Add(meter);

        return meter;
    }

    private MeterReading Add(MeterReading reading)
    {
        reading.AssignId(_nextReadingId++);
        Readings.Add(reading);

        return reading;
    }

    private MeterExternalId Add(MeterExternalId link)
    {
        link.AssignId(_nextLinkId++);
        ExternalIds.Add(link);

        return link;
    }
}
