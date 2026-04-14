using AzureVmAutoscheduler.Models;

namespace AzureVmAutoscheduler.Services;

public interface IVmPowerActionExecutor
{
    Task ExecuteAsync(IEnumerable<PowerActionDecision> decisions, CancellationToken cancellationToken);
}
