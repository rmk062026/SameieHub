using SameieHub.Domain;

namespace SameieHub.Tests.Domain;

/// <summary>Made-up statements of the sub meter count, for tests of the reconciler that do not store anything.</summary>
internal static class TestSetups
{
    private static readonly DateTime Confirmed = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>A statement that the facility has the count from the first possible time.</summary>
    public static FacilitySetup Declared(int count, DateTime? validFrom = null, bool verified = false, int id = 1)
    {
        var setup = new FacilitySetup(
            1, validFrom ?? MeterReading.MinReadAt, count, verified ? Confirmed : null, "Oppgitt i testen", Confirmed);
        setup.AssignId(id);

        return setup;
    }

    public static List<FacilitySetup> Only(int count) => [Declared(count)];

    /// <summary>States the count for the whole of time, as an owner would who has not checked the facility.</summary>
    public static Task<FacilitySetup> DeclareAsync(this ChargingService service, int count)
    {
        return service.RegisterFacilitySetupAsync(MeterReading.MinReadAt, count, null, "Oppgitt i testen");
    }
}
