using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AzureVmAutoscheduler.Services;

public sealed class VmPollingWorker : BackgroundService
{
    private readonly IAzureVmCollector _collector;
    private readonly ICsvStore _csvStore;
    private readonly IPowerActionService _powerActionService;
    private readonly IVmPowerActionExecutor _executor;
    private readonly AutoschedulerOptions _options;
    private readonly ILogger<VmPollingWorker> _logger;

    public VmPollingWorker(
        IAzureVmCollector collector,
        ICsvStore csvStore,
        IPowerActionService powerActionService,
        IVmPowerActionExecutor executor,
        IOptions<AutoschedulerOptions> options,
        ILogger<VmPollingWorker> logger)
    {
        _collector = collector;
        _csvStore = csvStore;
        _powerActionService = powerActionService;
        _executor = executor;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "VmPollingWorker started. Interval={Interval}, MaxRunningDuration={MaxRun}, DryRun={DryRun}",
            _options.PollingInterval,
            _options.MaxRunningDuration,
            _options.DryRun);

        using var timer = new PeriodicTimer(_options.PollingInterval);

        try
        {
            await PollOnceAsync(stoppingToken).ConfigureAwait(false);

            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await PollOnceAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("VmPollingWorker stopping (cancellation requested)");
        }
    }

    private async Task PollOnceAsync(CancellationToken cancellationToken)
    {
        var nowUtc = DateTime.UtcNow;
        var cycleStarted = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            _logger.LogInformation("Poll cycle started at {NowUtc:o}", nowUtc);

            var snapshotsTask = _collector.CollectAsync(cancellationToken);
            var historyTask = _csvStore.ReadAllAsync(cancellationToken);

            await Task.WhenAll(snapshotsTask, historyTask).ConfigureAwait(false);

            var snapshots = await snapshotsTask.ConfigureAwait(false);
            var history = await historyTask.ConfigureAwait(false);

            var records = snapshots.Select(s => VmPollRecord.From(s, nowUtc)).ToList();
            await _csvStore.AppendAsync(records, cancellationToken).ConfigureAwait(false);

            var decisions = _powerActionService.Decide(snapshots, history, nowUtc);

            if (decisions.Count > 0)
            {
                _logger.LogInformation("Poll cycle produced {Count} power action(s)", decisions.Count);
                foreach (var d in decisions)
                {
                    _logger.LogInformation(
                        " -> {Action} {Sub}/{Rg}/{Vm}: {Reason}",
                        d.Action, d.Vm.SubscriptionId, d.Vm.ResourceGroup, d.Vm.Name, d.Reason);
                }
                await _executor.ExecuteAsync(decisions, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _logger.LogDebug("Poll cycle produced no power actions");
            }

            cycleStarted.Stop();
            _logger.LogInformation(
                "Poll cycle completed in {Elapsed}ms. VMs={Count}, Decisions={DecisionCount}",
                cycleStarted.ElapsedMilliseconds, snapshots.Count, decisions.Count);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Poll cycle failed after {Elapsed}ms (worker remains alive)", cycleStarted.ElapsedMilliseconds);
        }
    }
}
