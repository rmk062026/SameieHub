namespace SameieHub.Domain;

/// <summary>
/// Replaces physical meters, records what is known about them and links them to external identifiers. Every change is
/// planned by <see cref="MeterRegisterRules"/> from what is stored, inside the transaction that stores it.
/// </summary>
public class MeterRegisterService
{
    private readonly IMeterRegisterRepository _repository;
    private readonly TimeProvider _timeProvider;

    public MeterRegisterService(IMeterRegisterRepository repository, TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<MeterRegister> GetAsync()
    {
        return _repository.ReadAsync();
    }

    /// <inheritdoc cref="MeterRegisterRules.PlanReplacement"/>
    public Task<MeterReplacement> ReplaceMeterAsync(int oldMeterId, MeterReplacementDetails details)
    {
        return _repository.ReplaceAsync(register => MeterRegisterRules.PlanReplacement(register, oldMeterId, details, GetUtcNow()));
    }

    /// <inheritdoc cref="MeterRegisterRules.PlanAnnulment"/>
    public Task AnnulReplacementAsync(int replacementId, string reason)
    {
        return _repository.AnnulAsync(register => MeterRegisterRules.PlanAnnulment(register, replacementId, reason, GetUtcNow()));
    }

    /// <inheritdoc cref="MeterRegisterRules.PlanPhysicalDetails"/>
    public Task ChangePhysicalDetailsAsync(int meterId, string? serialNumber, DateTime? installedAt)
    {
        return _repository.SaveMeterAsync(register => MeterRegisterRules.PlanPhysicalDetails(register, meterId, serialNumber, installedAt, GetUtcNow()));
    }

    /// <inheritdoc cref="MeterRegisterRules.PlanLink"/>
    public Task<MeterExternalId> LinkExternalIdAsync(int meterId, string source, Guid externalId, DateTime validFrom, DateTime? validTo = null)
    {
        return _repository.SaveExternalIdAsync(register => MeterRegisterRules.PlanLink(register, meterId, source, externalId, validFrom, validTo, GetUtcNow()));
    }

    /// <inheritdoc cref="MeterRegisterRules.PlanLinkEnd"/>
    public Task EndExternalIdAsync(int linkId, DateTime validTo)
    {
        return _repository.SaveExternalIdAsync(register => MeterRegisterRules.PlanLinkEnd(register, linkId, validTo));
    }

    /// <inheritdoc cref="MeterRegisterRules.PlanLinkRemoval"/>
    public Task RemoveExternalIdAsync(int linkId, string reason)
    {
        return _repository.SaveExternalIdAsync(register => MeterRegisterRules.PlanLinkRemoval(register, linkId, reason, GetUtcNow()));
    }

    private DateTime GetUtcNow()
    {
        return _timeProvider.GetUtcNow().UtcDateTime;
    }
}
