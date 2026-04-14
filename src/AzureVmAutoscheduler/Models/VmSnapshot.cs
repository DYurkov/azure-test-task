namespace AzureVmAutoscheduler.Models;

public sealed record VmSnapshot(
    string SubscriptionId,
    string ResourceGroup,
    string Name,
    string ResourceId,
    IReadOnlyDictionary<string, string> Tags,
    PowerState PowerState)
{
    public const string AutoshutdownTagName = "Autoshutdown";
    public const string AutoshutdownTagEnabledValue = "1";

    public bool IsAutoshutdownEnabled
    {
        get
        {
            foreach (var kvp in Tags)
            {
                if (string.Equals(kvp.Key, AutoshutdownTagName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(kvp.Value, AutoshutdownTagEnabledValue, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
