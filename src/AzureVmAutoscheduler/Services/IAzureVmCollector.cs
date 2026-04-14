using AzureVmAutoscheduler.Models;

namespace AzureVmAutoscheduler.Services;

public interface IAzureVmCollector
{
    Task<IReadOnlyList<VmSnapshot>> CollectAsync(CancellationToken cancellationToken);
}
