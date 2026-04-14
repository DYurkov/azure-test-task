using AzureVmAutoscheduler.Models;

namespace AzureVmAutoscheduler.Services;

public interface IPowerActionService
{
    IReadOnlyList<PowerActionDecision> Decide(
        IReadOnlyList<VmSnapshot> currentSnapshots,
        IReadOnlyList<VmPollRecord> history,
        DateTime nowUtc);
}
