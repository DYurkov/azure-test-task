using AzureVmAutoscheduler.Models;

namespace AzureVmAutoscheduler.Tests;

public class PowerStateParserTests
{
    [Theory]
    [InlineData("PowerState/running", PowerState.Running)]
    [InlineData("PowerState/stopped", PowerState.Stopped)]
    [InlineData("PowerState/deallocated", PowerState.Deallocated)]
    [InlineData("PowerState/starting", PowerState.Starting)]
    [InlineData("PowerState/stopping", PowerState.Stopping)]
    [InlineData("PowerState/deallocating", PowerState.Deallocating)]
    public void Parse_WithCanonicalAzureCode_ReturnsExpectedState(string code, PowerState expected)
    {
        var actual = PowerStateParser.Parse(code);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("powerstate/running")]
    [InlineData("POWERSTATE/RUNNING")]
    [InlineData("PowerState/Running")]
    [InlineData("  PowerState/running  ")]
    public void Parse_IsCaseInsensitiveAndTrimmed(string code)
    {
        Assert.Equal(PowerState.Running, PowerStateParser.Parse(code));
    }

    [Theory]
    [InlineData("running", PowerState.Running)]
    [InlineData("stopped", PowerState.Stopped)]
    [InlineData("deallocated", PowerState.Deallocated)]
    public void Parse_WithoutPrefix_StillWorks(string code, PowerState expected)
    {
        Assert.Equal(expected, PowerStateParser.Parse(code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("PowerState/")]
    [InlineData("ProvisioningState/succeeded")]
    [InlineData("garbage")]
    public void Parse_WithInvalidInput_ReturnsUnknown(string? code)
    {
        Assert.Equal(PowerState.Unknown, PowerStateParser.Parse(code));
    }
}
