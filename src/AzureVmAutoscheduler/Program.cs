using Azure.Core;
using Azure.Identity;
using Azure.ResourceManager;
using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration
    .AddEnvironmentVariables(prefix: "AUTOSCHED_")
    .AddCommandLine(args);

builder.Services
    .AddOptions<AutoschedulerOptions>()
    .Bind(builder.Configuration.GetSection(AutoschedulerOptions.SectionName))
    .Validate(o => o.PollingInterval > TimeSpan.Zero, "PollingInterval must be positive")
    .Validate(o => o.MaxRunningDuration > TimeSpan.Zero, "MaxRunningDuration must be positive")
    .Validate(o => o.MaxDegreeOfParallelism > 0, "MaxDegreeOfParallelism must be positive")
    .Validate(o => !string.IsNullOrWhiteSpace(o.CsvFilePath), "CsvFilePath must be set")
    .ValidateOnStart();

builder.Services.AddSingleton<TokenCredential>(sp =>
{
    var options = sp.GetRequiredService<IOptions<AutoschedulerOptions>>().Value;
    var credentialOptions = new DefaultAzureCredentialOptions
    {
        ExcludeManagedIdentityCredential = options.ExcludeManagedIdentityCredential,
        ExcludeInteractiveBrowserCredential = options.ExcludeInteractiveBrowserCredential
    };
    if (!string.IsNullOrWhiteSpace(options.TenantId))
    {
        credentialOptions.TenantId = options.TenantId;
    }
    return new DefaultAzureCredential(credentialOptions);
});

builder.Services.AddSingleton(sp =>
{
    var credential = sp.GetRequiredService<TokenCredential>();
    return new ArmClient(credential);
});

builder.Services.AddSingleton<ICsvStore, CsvStore>();
builder.Services.AddSingleton<IPowerActionService, PowerActionService>();
builder.Services.AddSingleton<IAzureVmCollector, AzureVmCollector>();
builder.Services.AddSingleton<IVmPowerActionExecutor, VmPowerActionExecutor>();

builder.Services.AddHostedService<VmPollingWorker>();

builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "HH:mm:ss.fff ";
    options.IncludeScopes = false;
});
builder.Logging.AddFilter("AzureVmAutoscheduler", LogLevel.Information);

using var host = builder.Build();

try
{
    await host.RunAsync().ConfigureAwait(false);
}
catch (OperationCanceledException)
{
}
catch (Exception ex)
{
    await Console.Error.WriteLineAsync($"Fatal error: {ex}").ConfigureAwait(false);
    Environment.ExitCode = 1;
}
