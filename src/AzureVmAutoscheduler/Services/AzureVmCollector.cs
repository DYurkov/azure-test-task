using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Models;
using Azure.ResourceManager;
using Azure.ResourceManager.Compute;
using Azure.ResourceManager.Compute.Models;
using Azure.ResourceManager.Resources;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AzureVmAutoscheduler.Services;

public sealed class AzureVmCollector : IAzureVmCollector
{
    private readonly ArmClient _armClient;
    private readonly AutoschedulerOptions _options;
    private readonly ILogger<AzureVmCollector> _logger;

    public AzureVmCollector(
        ArmClient armClient,
        IOptions<AutoschedulerOptions> options,
        ILogger<AzureVmCollector> logger)
    {
        _armClient = armClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<VmSnapshot>> CollectAsync(CancellationToken cancellationToken)
    {
        var subscriptions = new List<SubscriptionResource>();
        try
        {
            await foreach (var sub in _armClient.GetSubscriptions().GetAllAsync(cancellationToken).ConfigureAwait(false))
            {
                subscriptions.Add(sub);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to enumerate Azure subscriptions");
            return Array.Empty<VmSnapshot>();
        }

        _logger.LogInformation("Found {SubscriptionCount} subscription(s) in tenant", subscriptions.Count);

        var subscriptionTasks = subscriptions
            .Select(sub => CollectForSubscriptionSafeAsync(sub, cancellationToken))
            .ToList();

        var results = await Task.WhenAll(subscriptionTasks).ConfigureAwait(false);
        var allSnapshots = results.SelectMany(r => r).ToList();

        _logger.LogInformation("Collected {VmCount} VM(s) across all subscriptions", allSnapshots.Count);
        return allSnapshots;
    }

    private async Task<List<VmSnapshot>> CollectForSubscriptionSafeAsync(
        SubscriptionResource subscription,
        CancellationToken cancellationToken)
    {
        var subId = subscription.Data?.SubscriptionId ?? subscription.Id.SubscriptionId ?? "unknown";
        try
        {
            return await CollectForSubscriptionAsync(subscription, subId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to collect VMs for subscription {SubscriptionId}", subId);
            return new List<VmSnapshot>();
        }
    }

    private async Task<List<VmSnapshot>> CollectForSubscriptionAsync(
        SubscriptionResource subscription,
        string subscriptionId,
        CancellationToken cancellationToken)
    {
        var vmResources = new List<VirtualMachineResource>();
        await foreach (var vm in subscription.GetVirtualMachinesAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
        {
            vmResources.Add(vm);
        }

        if (vmResources.Count == 0)
        {
            return new List<VmSnapshot>();
        }

        using var throttle = new SemaphoreSlim(_options.MaxDegreeOfParallelism);
        var snapshotTasks = vmResources
            .Select(vm => BuildSnapshotAsync(vm, subscriptionId, throttle, cancellationToken))
            .ToList();

        var results = await Task.WhenAll(snapshotTasks).ConfigureAwait(false);

        return results.Where(r => r is not null).Cast<VmSnapshot>().ToList();
    }

    private async Task<VmSnapshot?> BuildSnapshotAsync(
        VirtualMachineResource vm,
        string subscriptionId,
        SemaphoreSlim throttle,
        CancellationToken cancellationToken)
    {
        await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var data = vm.Data;
            var name = data.Name ?? data.Id?.Name ?? "unknown";
            var resourceGroup = vm.Id.ResourceGroupName ?? "unknown";

            var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (data.Tags is not null)
            {
                foreach (var kvp in data.Tags)
                {
                    tags[kvp.Key] = kvp.Value;
                }
            }

            var powerState = PowerState.Unknown;
            try
            {
                var instanceView = await vm.InstanceViewAsync(cancellationToken).ConfigureAwait(false);
                powerState = ExtractPowerState(instanceView.Value);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Failed to fetch instance view for VM {Vm} in RG {Rg}",
                    name, resourceGroup);
            }

            return new VmSnapshot(
                subscriptionId,
                resourceGroup,
                name,
                vm.Id.ToString(),
                tags,
                powerState);
        }
        finally
        {
            throttle.Release();
        }
    }

    private static PowerState ExtractPowerState(VirtualMachineInstanceView? instanceView)
    {
        if (instanceView?.Statuses is null)
        {
            return PowerState.Unknown;
        }

        foreach (var status in instanceView.Statuses)
        {
            if (status?.Code is not null
                && status.Code.StartsWith("PowerState/", StringComparison.OrdinalIgnoreCase))
            {
                return PowerStateParser.Parse(status.Code);
            }
        }

        return PowerState.Unknown;
    }
}
