using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Models;
using Microsoft.Extensions.Options;

namespace AzureVmAutoscheduler.Services;

public sealed class PowerActionService : IPowerActionService
{
    private readonly AutoschedulerOptions _options;

    public PowerActionService(IOptions<AutoschedulerOptions> options)
    {
        _options = options.Value;
    }

    public IReadOnlyList<PowerActionDecision> Decide(
        IReadOnlyList<VmSnapshot> currentSnapshots,
        IReadOnlyList<VmPollRecord> history,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(currentSnapshots);
        ArgumentNullException.ThrowIfNull(history);

        var historyByKey = history
            .GroupBy(r => BuildKey(r.SubscriptionId, r.ResourceGroup, r.ComputerName))
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<VmPollRecord>)g.OrderBy(r => r.TimestampUtc).ToList());

        var decisions = new List<PowerActionDecision>();

        foreach (var vm in currentSnapshots)
        {
            if (!vm.IsAutoshutdownEnabled)
            {
                continue;
            }

            switch (vm.PowerState)
            {
                case PowerState.Running:
                {
                    var key = BuildKey(vm.SubscriptionId, vm.ResourceGroup, vm.Name);
                    if (!historyByKey.TryGetValue(key, out var vmHistory))
                    {
                        break;
                    }

                    var runningSince = ComputeRunningSince(vmHistory);
                    if (runningSince is null)
                    {
                        break;
                    }

                    var elapsed = nowUtc - runningSince.Value;
                    if (elapsed > _options.MaxRunningDuration)
                    {
                        decisions.Add(new PowerActionDecision(
                            vm,
                            PowerActionType.PowerOff,
                            $"Running for {elapsed.TotalHours:F2}h exceeds threshold {_options.MaxRunningDuration.TotalHours}h"));
                    }
                    break;
                }

                case PowerState.Stopped:
                {
                    decisions.Add(new PowerActionDecision(
                        vm,
                        PowerActionType.Deallocate,
                        "VM is Stopped (allocated but OS off) - deallocating to stop billing"));
                    break;
                }
            }
        }

        return decisions;
    }

    internal static DateTime? ComputeRunningSince(IReadOnlyList<VmPollRecord> sortedAsc)
    {
        if (sortedAsc.Count == 0)
        {
            return null;
        }

        var lastNotRunningIndex = -1;
        for (var i = sortedAsc.Count - 1; i >= 0; i--)
        {
            if (sortedAsc[i].PowerState != PowerState.Running)
            {
                lastNotRunningIndex = i;
                break;
            }
        }

        if (lastNotRunningIndex == sortedAsc.Count - 1)
        {
            return null;
        }

        if (lastNotRunningIndex < 0)
        {
            return sortedAsc[0].TimestampUtc;
        }

        return sortedAsc[lastNotRunningIndex + 1].TimestampUtc;
    }

    private static string BuildKey(string subscriptionId, string resourceGroup, string name) =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{subscriptionId}/{resourceGroup}/{name}");
}
