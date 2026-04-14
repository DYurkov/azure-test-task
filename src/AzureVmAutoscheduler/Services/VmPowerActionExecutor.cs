using Azure;
using Azure.Core;
using Azure.ResourceManager;
using Azure.ResourceManager.Compute;
using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AzureVmAutoscheduler.Services;

public sealed class VmPowerActionExecutor : IVmPowerActionExecutor
{
    private readonly ArmClient _armClient;
    private readonly AutoschedulerOptions _options;
    private readonly ILogger<VmPowerActionExecutor> _logger;

    public VmPowerActionExecutor(
        ArmClient armClient,
        IOptions<AutoschedulerOptions> options,
        ILogger<VmPowerActionExecutor> logger)
    {
        _armClient = armClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task ExecuteAsync(IEnumerable<PowerActionDecision> decisions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decisions);

        var list = decisions as IReadOnlyCollection<PowerActionDecision> ?? decisions.ToList();
        if (list.Count == 0)
        {
            return;
        }

        using var throttle = new SemaphoreSlim(_options.MaxDegreeOfParallelism);
        var tasks = list.Select(d => ExecuteOneAsync(d, throttle, cancellationToken)).ToList();
        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private async Task ExecuteOneAsync(
        PowerActionDecision decision,
        SemaphoreSlim throttle,
        CancellationToken cancellationToken)
    {
        await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var vm = _armClient.GetVirtualMachineResource(new ResourceIdentifier(decision.Vm.ResourceId));

            if (_options.DryRun)
            {
                _logger.LogInformation(
                    "[DryRun] Would {Action} VM {Subscription}/{ResourceGroup}/{Name}: {Reason}",
                    decision.Action,
                    decision.Vm.SubscriptionId,
                    decision.Vm.ResourceGroup,
                    decision.Vm.Name,
                    decision.Reason);
                return;
            }

            _logger.LogInformation(
                "Executing {Action} on VM {Subscription}/{ResourceGroup}/{Name}: {Reason}",
                decision.Action,
                decision.Vm.SubscriptionId,
                decision.Vm.ResourceGroup,
                decision.Vm.Name,
                decision.Reason);

            switch (decision.Action)
            {
                case PowerActionType.PowerOff:
                    await vm.PowerOffAsync(WaitUntil.Started, skipShutdown: false, cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case PowerActionType.Deallocate:
                    await vm.DeallocateAsync(WaitUntil.Started, cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case PowerActionType.None:
                default:
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (RequestFailedException ex)
        {
            _logger.LogError(
                ex,
                "Azure request failed for {Action} on VM {Name}: status {Status}",
                decision.Action,
                decision.Vm.Name,
                ex.Status);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected error executing {Action} on VM {Name}",
                decision.Action,
                decision.Vm.Name);
        }
        finally
        {
            throttle.Release();
        }
    }
}
