using Quartz;

namespace TuCuota.Worker;

[DisallowConcurrentExecution]
public sealed class BillingGenerationJob(BillingGenerationCoordinator coordinator) : IJob
{
    public Task Execute(IJobExecutionContext context) => coordinator.ScanAsync(context.CancellationToken);
}
