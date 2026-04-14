using System.Globalization;
using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Models;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AzureVmAutoscheduler.Services;

public sealed class CsvStore : ICsvStore, IDisposable
{
    private readonly string _filePath;
    private readonly ILogger<CsvStore> _logger;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public CsvStore(IOptions<AutoschedulerOptions> options, ILogger<CsvStore> logger)
    {
        _filePath = Path.GetFullPath(options.Value.CsvFilePath);
        _logger = logger;
    }

    public async Task AppendAsync(IEnumerable<VmPollRecord> records, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(records);

        var materialized = records as IReadOnlyCollection<VmPollRecord> ?? records.ToList();
        if (materialized.Count == 0)
        {
            return;
        }

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureDirectoryExists();

            var writeHeader = !File.Exists(_filePath) || new FileInfo(_filePath).Length == 0;

            await using var stream = new FileStream(
                _filePath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.Read);
            await using var writer = new StreamWriter(stream);
            var config = new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                HasHeaderRecord = writeHeader
            };
            await using var csv = new CsvWriter(writer, config);
            csv.Context.RegisterClassMap<VmPollRecordMap>();

            if (writeHeader)
            {
                csv.WriteHeader<VmPollRecord>();
                await csv.NextRecordAsync().ConfigureAwait(false);
            }

            await csv.WriteRecordsAsync(materialized, cancellationToken).ConfigureAwait(false);
            _logger.LogDebug("Appended {Count} records to {File}", materialized.Count, _filePath);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<IReadOnlyList<VmPollRecord>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return Array.Empty<VmPollRecord>();
        }

        await using var stream = new FileStream(
            _filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null
        };
        using var csv = new CsvReader(reader, config);
        csv.Context.RegisterClassMap<VmPollRecordMap>();

        var records = new List<VmPollRecord>();
        await foreach (var record in csv.GetRecordsAsync<VmPollRecord>(cancellationToken).ConfigureAwait(false))
        {
            records.Add(record);
        }
        return records;
    }

    private void EnsureDirectoryExists()
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    public void Dispose()
    {
        _writeLock.Dispose();
    }
}
