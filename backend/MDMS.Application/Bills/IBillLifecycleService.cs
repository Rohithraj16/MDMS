namespace MDMS.Application.Bills;

public interface IBillLifecycleService
{
    Task<BillLifecycleResult> ProcessAsync(CancellationToken cancellationToken = default);
}

public sealed record BillLifecycleResult(int OverdueCount, int DueReminderCount);
