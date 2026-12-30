namespace Zbir.Infrastructure.Jobs;

public sealed class JobSignals(TimeProvider timeProvider)
{
    public JobSignal Messages { get; } = new(timeProvider);

    public JobSignal Payments { get; } = new(timeProvider);

    public void Notify()
    {
        Messages.Notify();
        Payments.Notify();
    }
}
