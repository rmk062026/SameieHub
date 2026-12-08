using SameieHub.Domain;

namespace SameieHub.Tests.Fakes;

/// <summary>
/// Passes every call on to another repository and starts one other change when the first change has read the register but
/// has not yet stored anything. This plays a second user who saves in exactly that gap.
/// </summary>
public class InterruptingPowerInvoiceRepository : IPowerInvoiceRepository
{
    private static readonly TimeSpan HeadStart = TimeSpan.FromMilliseconds(300);

    private readonly IPowerInvoiceRepository _inner;
    private Func<Task>? _afterPlanning;

    public InterruptingPowerInvoiceRepository(IPowerInvoiceRepository inner)
    {
        _inner = inner;
    }

    /// <summary>The other change, once it has been started.</summary>
    public Task Other { get; private set; } = Task.CompletedTask;

    /// <summary>Whether the other change got through while the first one was still unsaved.</summary>
    public bool OtherFinishedInTheGap { get; private set; }

    /// <summary>Starts the action once, after the next change has planned itself and before it is stored.</summary>
    public void InterruptAfterPlanning(Func<Task> action)
    {
        _afterPlanning = action;
    }

    public Task<PowerInvoiceRegister> ReadAsync() => _inner.ReadAsync();

    public Task SaveAsync(Func<PowerInvoiceRegister, PowerInvoicePlan> plan)
    {
        return _inner.SaveAsync(register =>
        {
            var change = plan(register);
            var interruption = _afterPlanning;
            _afterPlanning = null;

            if (interruption != null)
            {
                Other = Task.Run(interruption);
                OtherFinishedInTheGap = Task.WaitAny([Other], HeadStart) == 0;
            }

            return change;
        });
    }
}
