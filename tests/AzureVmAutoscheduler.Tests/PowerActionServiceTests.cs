using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Models;
using AzureVmAutoscheduler.Services;
using Microsoft.Extensions.Options;

namespace AzureVmAutoscheduler.Tests;

public class PowerActionServiceTests
{
    private static readonly DateTime Now = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);

    private static PowerActionService CreateService(TimeSpan? maxRunning = null) =>
        new(Options.Create(new AutoschedulerOptions
        {
            MaxRunningDuration = maxRunning ?? TimeSpan.FromHours(8)
        }));

    private static VmSnapshot Vm(
        PowerState state,
        bool autoshutdown = true,
        string name = "vm1",
        string rg = "rg1",
        string sub = "sub1")
    {
        var tags = new Dictionary<string, string>();
        if (autoshutdown)
        {
            tags["Autoshutdown"] = "1";
        }
        return new VmSnapshot(
            SubscriptionId: sub,
            ResourceGroup: rg,
            Name: name,
            ResourceId: $"/subscriptions/{sub}/resourceGroups/{rg}/providers/Microsoft.Compute/virtualMachines/{name}",
            Tags: tags,
            PowerState: state);
    }

    private static VmPollRecord Record(
        DateTime at,
        PowerState state,
        string name = "vm1",
        string rg = "rg1",
        string sub = "sub1") => new()
    {
        TimestampUtc = at,
        SubscriptionId = sub,
        ResourceGroup = rg,
        ComputerName = name,
        Autoshutdown = true,
        PowerState = state
    };

    [Fact]
    public void NonAutoshutdownVm_NoDecisions_RegardlessOfState()
    {
        var service = CreateService();
        var current = new[]
        {
            Vm(PowerState.Running, autoshutdown: false),
            Vm(PowerState.Stopped, autoshutdown: false, name: "vm2"),
            Vm(PowerState.Deallocated, autoshutdown: false, name: "vm3")
        };
        var history = Array.Empty<VmPollRecord>();

        var decisions = service.Decide(current, history, Now);

        Assert.Empty(decisions);
    }

    [Fact]
    public void RunningVm_WithoutHistory_NoDecision()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Running) };

        var decisions = service.Decide(current, Array.Empty<VmPollRecord>(), Now);

        Assert.Empty(decisions);
    }

    [Fact]
    public void RunningVm_RunningForNineHoursInHistory_DecidesPowerOff()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Running) };
        var history = Enumerable.Range(0, 10)
            .Select(i => Record(Now.AddHours(-9).AddMinutes(i * 5), PowerState.Running))
            .ToList();

        var decisions = service.Decide(current, history, Now);

        var decision = Assert.Single(decisions);
        Assert.Equal(PowerActionType.PowerOff, decision.Action);
        Assert.Equal("vm1", decision.Vm.Name);
        Assert.Contains("exceeds threshold", decision.Reason);
    }

    [Fact]
    public void RunningVm_RunningForSevenHoursInHistory_NoDecision()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Running) };
        var history = new[]
        {
            Record(Now.AddHours(-7), PowerState.Running),
            Record(Now.AddHours(-5), PowerState.Running),
            Record(Now.AddHours(-1), PowerState.Running)
        };

        var decisions = service.Decide(current, history, Now);

        Assert.Empty(decisions);
    }

    [Fact]
    public void RunningVm_TransitionFromStoppedFiveMinutesAgo_NoDecision()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Running) };
        var history = new[]
        {
            Record(Now.AddHours(-10), PowerState.Running),
            Record(Now.AddHours(-9), PowerState.Stopped),
            Record(Now.AddHours(-1), PowerState.Deallocated),
            Record(Now.AddMinutes(-5), PowerState.Running)
        };

        var decisions = service.Decide(current, history, Now);

        Assert.Empty(decisions);
    }

    [Fact]
    public void RunningVm_LastHistoricalRecordNotRunning_NoDecision()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Running) };
        var history = new[]
        {
            Record(Now.AddHours(-10), PowerState.Running),
            Record(Now.AddMinutes(-5), PowerState.Deallocated)
        };

        var decisions = service.Decide(current, history, Now);

        Assert.Empty(decisions);
    }

    [Fact]
    public void RunningVm_NineHoursAgoTransitionToRunning_DecidesPowerOff()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Running) };
        var history = new[]
        {
            Record(Now.AddHours(-11), PowerState.Deallocated),
            Record(Now.AddHours(-9), PowerState.Running),
            Record(Now.AddHours(-5), PowerState.Running),
            Record(Now.AddHours(-1), PowerState.Running)
        };

        var decisions = service.Decide(current, history, Now);

        var decision = Assert.Single(decisions);
        Assert.Equal(PowerActionType.PowerOff, decision.Action);
    }

    [Fact]
    public void StoppedVm_DecidesDeallocate()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Stopped) };

        var decisions = service.Decide(current, Array.Empty<VmPollRecord>(), Now);

        var decision = Assert.Single(decisions);
        Assert.Equal(PowerActionType.Deallocate, decision.Action);
        Assert.Contains("Stopped", decision.Reason);
    }

    [Fact]
    public void DeallocatedVm_NoDecision()
    {
        var service = CreateService();
        var current = new[] { Vm(PowerState.Deallocated) };

        var decisions = service.Decide(current, Array.Empty<VmPollRecord>(), Now);

        Assert.Empty(decisions);
    }

    [Fact]
    public void TransitionalStates_NoDecision()
    {
        var service = CreateService();
        var current = new[]
        {
            Vm(PowerState.Starting, name: "a"),
            Vm(PowerState.Stopping, name: "b"),
            Vm(PowerState.Deallocating, name: "c"),
            Vm(PowerState.Unknown, name: "d")
        };

        var decisions = service.Decide(current, Array.Empty<VmPollRecord>(), Now);

        Assert.Empty(decisions);
    }

    [Fact]
    public void MixedFleet_OnlyEligibleVmsGetDecisions()
    {
        var service = CreateService();
        var current = new[]
        {
            Vm(PowerState.Running, autoshutdown: false, name: "keep-running"),
            Vm(PowerState.Running, name: "run-too-long"),
            Vm(PowerState.Stopped, name: "stopped-autoshut"),
            Vm(PowerState.Stopped, autoshutdown: false, name: "stopped-ignore")
        };
        var history = new[]
        {
            Record(Now.AddHours(-10), PowerState.Running, name: "run-too-long"),
            Record(Now.AddHours(-5), PowerState.Running, name: "run-too-long"),
            Record(Now.AddHours(-1), PowerState.Running, name: "run-too-long")
        };

        var decisions = service.Decide(current, history, Now);

        Assert.Equal(2, decisions.Count);
        Assert.Contains(decisions, d => d.Action == PowerActionType.PowerOff && d.Vm.Name == "run-too-long");
        Assert.Contains(decisions, d => d.Action == PowerActionType.Deallocate && d.Vm.Name == "stopped-autoshut");
    }

    [Fact]
    public void CustomMaxRunningDuration_IsHonored()
    {
        var service = CreateService(maxRunning: TimeSpan.FromHours(2));
        var current = new[] { Vm(PowerState.Running) };
        var history = new[]
        {
            Record(Now.AddMinutes(-150), PowerState.Running),
            Record(Now.AddMinutes(-60), PowerState.Running)
        };

        var decisions = service.Decide(current, history, Now);

        var decision = Assert.Single(decisions);
        Assert.Equal(PowerActionType.PowerOff, decision.Action);
    }
}
