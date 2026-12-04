namespace SameieHub.Domain;

/// <summary>
/// The physical meters with their readings, replacements and external links, as they are stored at one moment. A change of
/// the register is planned from this, inside the database transaction that stores the change.
/// </summary>
/// <param name="Readings">The readings that are not deleted.</param>
public record MeterRegister(
    IReadOnlyList<Meter> Meters,
    IReadOnlyList<MeterReading> Readings,
    IReadOnlyList<MeterReadingRevision> Revisions,
    IReadOnlyList<MeterReplacement> Replacements,
    IReadOnlyList<MeterExternalId> ExternalIds)
{
    /// <exception cref="KeyNotFoundException">No meter has the Id.</exception>
    public Meter MeterWithId(int meterId)
    {
        return Meters.FirstOrDefault(meter => meter.Id == meterId)
            ?? throw new KeyNotFoundException($"Meter {meterId} was not found.");
    }

    public IReadOnlyList<MeterReading> ReadingsOf(int meterId)
    {
        return MeterHistory.Sort(Readings.Where(reading => reading.MeterId == meterId));
    }

    /// <summary>The replacement that put the meter in service, or null.</summary>
    public MeterReplacement? ReplacementThatInstalled(int meterId)
    {
        return Replacements.FirstOrDefault(replacement => replacement.NewMeterId == meterId && !replacement.IsAnnulled);
    }

    /// <summary>The replacement that took the meter out of service, or null.</summary>
    public MeterReplacement? ReplacementThatRetired(int meterId)
    {
        return Replacements.FirstOrDefault(replacement => replacement.OldMeterId == meterId && !replacement.IsAnnulled);
    }

    /// <summary>The links of a meter that are not removed, oldest first.</summary>
    public IReadOnlyList<MeterExternalId> LinksOf(int meterId)
    {
        return ExternalIds.Where(link => link.MeterId == meterId && !link.IsRemoved).OrderBy(link => link.ValidFrom).ToList();
    }
}

/// <summary>A planned replacement. The new meter is stored first; the readings need its Id, and the record needs theirs.</summary>
public class MeterReplacementPlan
{
    private readonly MeterRegister _register;
    private readonly MeterReplacementDetails _details;
    private readonly DateTime _now;

    internal MeterReplacementPlan(
        MeterRegister register, Meter oldMeter, Meter newMeter, MeterReading? endReading, MeterReplacementDetails details, DateTime now)
    {
        _register = register;
        _details = details;
        _now = now;
        OldMeter = oldMeter;
        NewMeter = newMeter;
        EndReading = endReading;
    }

    /// <summary>The replaced meter, now retired.</summary>
    public Meter OldMeter { get; }

    /// <summary>The meter that takes over. It has no Id until it is stored.</summary>
    public Meter NewMeter { get; }

    /// <summary>The end reading of the old meter, or null when it was not read.</summary>
    public MeterReading? EndReading { get; }

    /// <summary>The start reading of the new meter, or null when it was not read. Call after the new meter is stored.</summary>
    public MeterReading? CreateStartReading()
    {
        return _details.NewStartKwh is { } kwh
            ? new MeterReading(NewMeter.Id, new MeterReadingDetails { ReadAt = _details.ReplacedAt, Kwh = kwh }, _now)
            : null;
    }

    /// <summary>The record of the replacement. Call after the readings are stored.</summary>
    public MeterReplacement CreateRecord(MeterReading? startReading)
    {
        return new MeterReplacement(OldMeter.Id, NewMeter.Id, _details.ReplacedAt, _details.Reason, EndReading, startReading, _now);
    }

    /// <summary>
    /// The links of the old meter that reach past the replacement are ended at it, and the same external ids continue on
    /// the new meter from it. Returns the ended links and the new ones. Call once, after the new meter is stored.
    /// </summary>
    public (IReadOnlyList<MeterExternalId> Ended, IReadOnlyList<MeterExternalId> Added) MoveLinks()
    {
        var ended = new List<MeterExternalId>();
        var added = new List<MeterExternalId>();

        foreach (var link in _register.LinksOf(OldMeter.Id))
        {
            if (link.ValidTo != null && link.ValidTo <= _details.ReplacedAt)
            {
                continue;
            }

            added.Add(new MeterExternalId(NewMeter.Id, link.Source, link.ExternalId, _details.ReplacedAt, link.ValidTo, _now));
            link.ChangeEnd(_details.ReplacedAt);
            ended.Add(link);
        }

        return (ended, added);
    }
}

/// <summary>Everything that changes when a replacement is annulled. All of it is stored together.</summary>
public record MeterReplacementAnnulment(
    MeterReplacement Replacement,
    Meter OldMeter,
    Meter NewMeter,
    IReadOnlyList<(MeterReading Reading, MeterReadingRevision Revision)> DeletedReadings,
    IReadOnlyList<MeterExternalId> ChangedLinks);

/// <summary>
/// The rules for replacing physical meters and for linking them to external identifiers. A method that refuses a change
/// stores nothing; the objects of the register it was given must then not be reused.
/// </summary>
public static class MeterRegisterRules
{
    /// <exception cref="KeyNotFoundException">No meter has the Id.</exception>
    /// <exception cref="ArgumentException">
    /// A value is missing or invalid (ParamName "ReplacedAt", "Reason", "NewSerialNumber", "OldEndKwh" or "NewStartKwh").
    /// </exception>
    /// <exception cref="MeterReadingSequenceException">The end value is lower than an earlier reading of the old meter.</exception>
    /// <exception cref="MeterRegisterException">The replacement is not possible.</exception>
    public static MeterReplacementPlan PlanReplacement(MeterRegister register, int oldMeterId, MeterReplacementDetails details, DateTime now)
    {
        var old = register.MeterWithId(oldMeterId);
        if (!old.IsInService)
        {
            throw new MeterRegisterException(MeterRegisterProblem.MeterNotInService);
        }

        var replacedAt = details.ReplacedAt;
        if (replacedAt.Kind != DateTimeKind.Utc || replacedAt < MeterReading.MinReadAt || replacedAt > now)
        {
            throw new ArgumentException("The replacement time must be a past UTC time.", nameof(MeterReplacementDetails.ReplacedAt));
        }

        if (old.InstalledAt != null && replacedAt <= old.InstalledAt)
        {
            throw new MeterRegisterException(MeterRegisterProblem.NotAfterInstallation);
        }

        MeterReplacement.NormalizeReason(details.Reason);
        EnsureValueOrNotRead(details.OldEndKwh, details.OldEndNotRead, nameof(MeterReplacementDetails.OldEndKwh));
        EnsureValueOrNotRead(details.NewStartKwh, details.NewStartNotRead, nameof(MeterReplacementDetails.NewStartKwh));

        var oldReadings = register.ReadingsOf(old.Id);
        if (oldReadings.Any(reading => reading.ReadAt >= replacedAt))
        {
            throw new MeterRegisterException(MeterRegisterProblem.ReadingsAtOrAfterReplacement);
        }

        var serial = NormalizeNewSerialNumber(details.NewSerialNumber);
        if (old.HasSerialNumber(serial))
        {
            throw new MeterRegisterException(MeterRegisterProblem.SameSerialNumber);
        }

        EnsureSerialNumberIsFree(register, serial, old.Id);

        if (register.LinksOf(old.Id).Any(link => link.ValidFrom >= replacedAt))
        {
            throw new MeterRegisterException(MeterRegisterProblem.LinkStartsAfterReplacement);
        }

        MeterReading? endReading = null;
        if (details.OldEndKwh is { } endKwh)
        {
            CheckKwh(endKwh, nameof(MeterReplacementDetails.OldEndKwh));
            endReading = new MeterReading(old.Id, new MeterReadingDetails { ReadAt = replacedAt, Kwh = endKwh }, now);
            try
            {
                MeterHistory.EnsureFits(oldReadings, replacedAt, endKwh);
            }
            catch (MeterReadingSequenceException exception)
            {
                throw exception.ForMeter(old.Id);
            }
        }

        if (details.NewStartKwh is { } startKwh)
        {
            CheckKwh(startKwh, nameof(MeterReplacementDetails.NewStartKwh));
        }

        var newMeter = Meter.CreateReplacement(old, serial, replacedAt, now);
        old.Retire(replacedAt);

        return new MeterReplacementPlan(register, old, newMeter, endReading, details, now);
    }

    /// <summary>
    /// Annuls a replacement that was registered by mistake: the old meter is back in service, the new one is marked as never
    /// installed, the readings the replacement registered are deleted with history, and the links are as before.
    /// Readings registered on their own are not touched, also when they are at the time of the replacement.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No replacement has the Id.</exception>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    /// <exception cref="MeterRegisterException">The replacement can no longer be annulled.</exception>
    public static MeterReplacementAnnulment PlanAnnulment(MeterRegister register, int replacementId, string reason, DateTime now)
    {
        var replacement = register.Replacements.FirstOrDefault(existing => existing.Id == replacementId)
            ?? throw new KeyNotFoundException($"Replacement {replacementId} was not found.");
        var normalized = MeterReplacement.NormalizeReason(reason);

        var problem = FindAnnulmentProblem(register, replacement);
        if (problem != null)
        {
            throw new MeterRegisterException(problem.Value);
        }

        var oldMeter = register.MeterWithId(replacement.OldMeterId);
        var newMeter = register.MeterWithId(replacement.NewMeterId);
        EnsureSerialNumberIsFree(register, oldMeter.SerialNumber, newMeter.Id);

        var changedLinks = RestoreLinks(register, replacement, normalized, now);

        var deleted = new List<(MeterReading, MeterReadingRevision)>();
        // Only the recorded Ids tell which readings the replacement registered. The time does not: others can be added at it.
        var registeredByTheReplacement = register.Readings
            .Where(reading => reading.Id == replacement.EndReadingId || reading.Id == replacement.StartReadingId)
            .ToList();
        foreach (var reading in registeredByTheReplacement)
        {
            var number = register.Revisions.Count(revision => revision.ReadingId == reading.Id) + 1;
            var revision = MeterReadingRevision.Capture(reading, number, MeterReadingChangeKind.Deleted, normalized, now);
            reading.Delete(now);
            deleted.Add((reading, revision));
        }

        newMeter.AnnulInstallation();
        oldMeter.ReturnToService();
        replacement.Annul(normalized, now);

        return new MeterReplacementAnnulment(replacement, oldMeter, newMeter, deleted, changedLinks);
    }

    /// <summary>Why the replacement cannot be annulled, or null when it can.</summary>
    public static MeterRegisterProblem? FindAnnulmentProblem(MeterRegister register, MeterReplacement replacement)
    {
        if (replacement.IsAnnulled)
        {
            return MeterRegisterProblem.AlreadyAnnulled;
        }

        var newMeter = register.MeterWithId(replacement.NewMeterId);
        if (!newMeter.IsInService)
        {
            return MeterRegisterProblem.NewMeterReplaced;
        }

        // Any other reading of the new meter would be left on a meter that was never installed.
        return register.ReadingsOf(newMeter.Id).Any(reading => reading.Id != replacement.StartReadingId)
            ? MeterRegisterProblem.NewMeterHasReadings
            : null;
    }

    /// <summary>Records or corrects the serial number and installation time of a physical meter.</summary>
    /// <exception cref="KeyNotFoundException">No meter has the Id.</exception>
    /// <exception cref="ArgumentException">A value is invalid (ParamName "SerialNumber" or "InstalledAt").</exception>
    /// <exception cref="MeterRegisterException">The values do not fit the other meters, the readings or a replacement.</exception>
    public static Meter PlanPhysicalDetails(MeterRegister register, int meterId, string? serialNumber, DateTime? installedAt, DateTime now)
    {
        var meter = register.MeterWithId(meterId);
        if (meter.IsAnnulled)
        {
            throw new MeterRegisterException(MeterRegisterProblem.MeterNotInService);
        }

        var serial = Meter.NormalizeSerialNumber(serialNumber);
        if (meter.IsInService)
        {
            EnsureSerialNumberIsFree(register, serial, meter.Id);
        }

        if (installedAt != meter.InstalledAt)
        {
            if (register.ReplacementThatInstalled(meter.Id) != null)
            {
                throw new MeterRegisterException(MeterRegisterProblem.InstallationSetByReplacement);
            }

            if (installedAt > now)
            {
                throw new ArgumentException("The installation cannot be in the future.", nameof(Meter.InstalledAt));
            }

            if (installedAt != null && register.ReadingsOf(meter.Id).Any(reading => reading.ReadAt < installedAt))
            {
                throw new MeterRegisterException(MeterRegisterProblem.ReadingsBeforeInstallation);
            }

            if (installedAt != null && register.LinksOf(meter.Id).Any(link => link.ValidFrom < installedAt))
            {
                throw new MeterRegisterException(MeterRegisterProblem.LinkOutsideService);
            }
        }

        meter.ChangePhysicalDetails(serial, installedAt);

        return meter;
    }

    /// <summary>A new link from an external id to a physical meter.</summary>
    /// <exception cref="KeyNotFoundException">No meter has the Id.</exception>
    /// <exception cref="ArgumentException">A value is invalid (ParamName "Source", "ExternalId", "ValidFrom" or "ValidTo").</exception>
    /// <exception cref="MeterRegisterException">The link overlaps another link, or is outside the service of the meter.</exception>
    public static MeterExternalId PlanLink(
        MeterRegister register, int meterId, string source, Guid externalId, DateTime validFrom, DateTime? validTo, DateTime now)
    {
        var meter = register.MeterWithId(meterId);
        var link = new MeterExternalId(meter.Id, source, externalId, validFrom, validTo, now);
        if (validFrom > now)
        {
            throw new ArgumentException("A link cannot start in the future.", nameof(MeterExternalId.ValidFrom));
        }

        EnsureLinkFits(register, meter, link);

        return link;
    }

    /// <summary>Sets the time an existing link ends.</summary>
    /// <exception cref="KeyNotFoundException">No link that is not removed has the Id.</exception>
    /// <exception cref="ArgumentException">The end is not after the start (ParamName "ValidTo").</exception>
    /// <exception cref="MeterRegisterException">The new period overlaps another link, or is outside the service of the meter.</exception>
    public static MeterExternalId PlanLinkEnd(MeterRegister register, int linkId, DateTime validTo)
    {
        var link = LinkWithId(register, linkId);
        link.ChangeEnd(validTo);
        EnsureLinkFits(register, register.MeterWithId(link.MeterId), link);

        return link;
    }

    /// <summary>Removes a link that was registered wrongly.</summary>
    /// <exception cref="KeyNotFoundException">No link that is not removed has the Id.</exception>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    public static MeterExternalId PlanLinkRemoval(MeterRegister register, int linkId, string reason, DateTime now)
    {
        var link = LinkWithId(register, linkId);
        link.Remove(reason, now);

        return link;
    }

    /// <summary>The value rule of a reading, with the name of the field of the replacement.</summary>
    private static void CheckKwh(decimal kwh, string field)
    {
        try
        {
            MeterReading.CheckKwh(kwh);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException(exception.Message, field, exception);
        }
    }

    private static void EnsureValueOrNotRead(decimal? kwh, bool notRead, string field)
    {
        if (kwh == null && !notRead)
        {
            throw new ArgumentException("Give the value, or state that the meter was not read.", field);
        }

        if (kwh != null && notRead)
        {
            throw new ArgumentException("A meter that was not read cannot have a value.", field);
        }
    }

    private static string? NormalizeNewSerialNumber(string? serialNumber)
    {
        try
        {
            return Meter.NormalizeSerialNumber(serialNumber);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException(exception.Message, nameof(MeterReplacementDetails.NewSerialNumber), exception);
        }
    }

    private static void EnsureSerialNumberIsFree(MeterRegister register, string? serialNumber, int exceptMeterId)
    {
        if (register.Meters.Any(meter => meter.Id != exceptMeterId && meter.IsInService && meter.HasSerialNumber(serialNumber)))
        {
            throw new MeterRegisterException(MeterRegisterProblem.SerialNumberInUse);
        }
    }

    private static MeterExternalId LinkWithId(MeterRegister register, int linkId)
    {
        return register.ExternalIds.FirstOrDefault(link => link.Id == linkId && !link.IsRemoved)
            ?? throw new KeyNotFoundException($"Link {linkId} was not found.");
    }

    private static void EnsureLinkFits(MeterRegister register, Meter meter, MeterExternalId link)
    {
        var startsOutside = meter.InstalledAt != null && link.ValidFrom < meter.InstalledAt;
        var endsOutside = meter.RetiredAt != null && (link.ValidTo == null || link.ValidTo > meter.RetiredAt);
        if (meter.IsAnnulled || startsOutside || endsOutside)
        {
            throw new MeterRegisterException(MeterRegisterProblem.LinkOutsideService);
        }

        foreach (var other in register.ExternalIds)
        {
            var isTheSameLink = ReferenceEquals(other, link) || (link.Id != 0 && other.Id == link.Id);
            if (isTheSameLink || !other.HasSource(link.Source) || !other.Overlaps(link))
            {
                continue;
            }

            if (other.ExternalId == link.ExternalId)
            {
                throw new MeterRegisterException(MeterRegisterProblem.ExternalIdOverlap);
            }

            if (other.MeterId == link.MeterId)
            {
                throw new MeterRegisterException(MeterRegisterProblem.MeterLinkOverlap);
            }
        }
    }

    /// <summary>The links of the new meter are removed, and those ended at the replacement get their old end back.</summary>
    private static List<MeterExternalId> RestoreLinks(MeterRegister register, MeterReplacement replacement, string reason, DateTime now)
    {
        var ofNewMeter = register.LinksOf(replacement.NewMeterId);
        var restored = new List<(MeterExternalId Link, DateTime? End)>();

        foreach (var link in register.LinksOf(replacement.OldMeterId).Where(link => link.ValidTo == replacement.ReplacedAt))
        {
            var continuation = ofNewMeter.FirstOrDefault(other => other.ValidFrom == replacement.ReplacedAt
                && other.ExternalId == link.ExternalId && other.HasSource(link.Source));
            if (continuation != null)
            {
                restored.Add((link, continuation.ValidTo));
            }
        }

        // Checked before anything is changed: an external id can have been linked elsewhere in the meantime.
        foreach (var (link, end) in restored)
        {
            var conflict = register.ExternalIds.Any(other => other.Id != link.Id
                && other.MeterId != replacement.NewMeterId
                && !other.IsRemoved
                && other.HasSource(link.Source)
                && (other.ExternalId == link.ExternalId || other.MeterId == link.MeterId)
                && link.OverlapsPeriod(other.ValidFrom, other.ValidTo, end));
            if (conflict)
            {
                throw new MeterRegisterException(MeterRegisterProblem.ExternalIdOverlap);
            }
        }

        var changed = new List<MeterExternalId>();
        foreach (var link in ofNewMeter)
        {
            link.Remove(reason, now);
            changed.Add(link);
        }

        foreach (var (link, end) in restored)
        {
            link.ChangeEnd(end);
            changed.Add(link);
        }

        return changed;
    }
}
