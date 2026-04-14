namespace AzureVmAutoscheduler.Configuration;

public sealed class AutoschedulerOptions
{
    public const string SectionName = "Autoscheduler";

    public string CsvFilePath { get; set; } = "vm-poll.csv";

    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan MaxRunningDuration { get; set; } = TimeSpan.FromHours(8);

    public int MaxDegreeOfParallelism { get; set; } = 16;

    public bool DryRun { get; set; } = false;

    public bool ExcludeManagedIdentityCredential { get; set; } = false;

    public bool ExcludeInteractiveBrowserCredential { get; set; } = true;

    public string? TenantId { get; set; }
}
