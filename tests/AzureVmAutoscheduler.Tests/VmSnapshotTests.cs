using AzureVmAutoscheduler.Models;

namespace AzureVmAutoscheduler.Tests;

public class VmSnapshotTests
{
    private static VmSnapshot Create(IDictionary<string, string>? tags = null) => new(
        SubscriptionId: "sub1",
        ResourceGroup: "rg1",
        Name: "vm1",
        ResourceId: "/subscriptions/sub1/resourceGroups/rg1/providers/Microsoft.Compute/virtualMachines/vm1",
        Tags: (IReadOnlyDictionary<string, string>)(tags ?? new Dictionary<string, string>()),
        PowerState: PowerState.Running);

    [Fact]
    public void IsAutoshutdownEnabled_True_WhenTagIsExactlyOne()
    {
        var snapshot = Create(new Dictionary<string, string> { ["Autoshutdown"] = "1" });
        Assert.True(snapshot.IsAutoshutdownEnabled);
    }

    [Fact]
    public void IsAutoshutdownEnabled_True_WhenTagKeyCasingDiffers()
    {
        var snapshot = Create(new Dictionary<string, string> { ["autoshutdown"] = "1" });
        Assert.True(snapshot.IsAutoshutdownEnabled);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("true")]
    [InlineData("")]
    [InlineData(" 1 ")]
    public void IsAutoshutdownEnabled_False_WhenValueIsNotExactlyOne(string value)
    {
        var snapshot = Create(new Dictionary<string, string> { ["Autoshutdown"] = value });
        Assert.False(snapshot.IsAutoshutdownEnabled);
    }

    [Fact]
    public void IsAutoshutdownEnabled_False_WhenTagMissing()
    {
        var snapshot = Create(new Dictionary<string, string> { ["Environment"] = "prod" });
        Assert.False(snapshot.IsAutoshutdownEnabled);
    }

    [Fact]
    public void IsAutoshutdownEnabled_False_WhenNoTags()
    {
        var snapshot = Create();
        Assert.False(snapshot.IsAutoshutdownEnabled);
    }
}
