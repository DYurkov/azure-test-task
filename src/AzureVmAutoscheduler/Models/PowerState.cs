namespace AzureVmAutoscheduler.Models;

public enum PowerState
{
    Unknown = 0,
    Starting = 1,
    Running = 2,
    Stopping = 3,
    Stopped = 4,
    Deallocating = 5,
    Deallocated = 6
}

public static class PowerStateParser
{
    private const string PowerStatePrefix = "PowerState/";

    public static PowerState Parse(string? azureStatusCode)
    {
        if (string.IsNullOrWhiteSpace(azureStatusCode))
        {
            return PowerState.Unknown;
        }

        var code = azureStatusCode.Trim();
        if (code.StartsWith(PowerStatePrefix, StringComparison.OrdinalIgnoreCase))
        {
            code = code[PowerStatePrefix.Length..];
        }

        return code.ToLowerInvariant() switch
        {
            "starting" => PowerState.Starting,
            "running" => PowerState.Running,
            "stopping" => PowerState.Stopping,
            "stopped" => PowerState.Stopped,
            "deallocating" => PowerState.Deallocating,
            "deallocated" => PowerState.Deallocated,
            _ => PowerState.Unknown
        };
    }
}
