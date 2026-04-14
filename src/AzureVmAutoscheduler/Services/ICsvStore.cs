using AzureVmAutoscheduler.Models;

namespace AzureVmAutoscheduler.Services;

public interface ICsvStore
{
    Task AppendAsync(IEnumerable<VmPollRecord> records, CancellationToken cancellationToken);

    Task<IReadOnlyList<VmPollRecord>> ReadAllAsync(CancellationToken cancellationToken);
}
