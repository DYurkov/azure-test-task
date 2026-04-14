using AzureVmAutoscheduler.Configuration;
using AzureVmAutoscheduler.Models;
using AzureVmAutoscheduler.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AzureVmAutoscheduler.Tests;

public sealed class CsvStoreTests : IDisposable
{
    private readonly string _tempFile;
    private readonly CsvStore _store;

    public CsvStoreTests()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), $"autoscheduler_test_{Guid.NewGuid():N}.csv");
        var options = Options.Create(new AutoschedulerOptions { CsvFilePath = _tempFile });
        _store = new CsvStore(options, NullLogger<CsvStore>.Instance);
    }

    public void Dispose()
    {
        _store.Dispose();
        if (File.Exists(_tempFile))
        {
            File.Delete(_tempFile);
        }
    }

    private static VmPollRecord MakeRecord(
        DateTime at,
        PowerState state,
        string name = "vm1",
        bool autoshutdown = true) => new()
    {
        TimestampUtc = DateTime.SpecifyKind(at, DateTimeKind.Utc),
        SubscriptionId = "sub-42",
        ResourceGroup = "rg-demo",
        ComputerName = name,
        Autoshutdown = autoshutdown,
        PowerState = state
    };

    [Fact]
    public async Task ReadAll_WhenFileDoesNotExist_ReturnsEmpty()
    {
        var result = await _store.ReadAllAsync(CancellationToken.None);
        Assert.Empty(result);
    }

    [Fact]
    public async Task Append_ThenRead_PreservesAllFields()
    {
        var now = DateTime.UtcNow.AddTicks(-(DateTime.UtcNow.Ticks % TimeSpan.TicksPerSecond));
        var records = new[]
        {
            MakeRecord(now, PowerState.Running, "vm-a"),
            MakeRecord(now.AddMinutes(5), PowerState.Stopped, "vm-b", autoshutdown: false),
            MakeRecord(now.AddMinutes(10), PowerState.Deallocated, "vm-c")
        };

        await _store.AppendAsync(records, CancellationToken.None);
        var readBack = await _store.ReadAllAsync(CancellationToken.None);

        Assert.Equal(3, readBack.Count);
        for (var i = 0; i < records.Length; i++)
        {
            Assert.Equal(records[i].TimestampUtc, readBack[i].TimestampUtc);
            Assert.Equal(records[i].SubscriptionId, readBack[i].SubscriptionId);
            Assert.Equal(records[i].ResourceGroup, readBack[i].ResourceGroup);
            Assert.Equal(records[i].ComputerName, readBack[i].ComputerName);
            Assert.Equal(records[i].Autoshutdown, readBack[i].Autoshutdown);
            Assert.Equal(records[i].PowerState, readBack[i].PowerState);
        }
    }

    [Fact]
    public async Task Append_Twice_IsAppendOnlyAndPreservesOrder()
    {
        var now = DateTime.UtcNow;
        var batch1 = new[]
        {
            MakeRecord(now, PowerState.Running, "vm-a"),
            MakeRecord(now, PowerState.Stopped, "vm-b")
        };
        var batch2 = new[]
        {
            MakeRecord(now.AddMinutes(5), PowerState.Running, "vm-a"),
            MakeRecord(now.AddMinutes(5), PowerState.Deallocated, "vm-b")
        };

        await _store.AppendAsync(batch1, CancellationToken.None);
        await _store.AppendAsync(batch2, CancellationToken.None);

        var all = await _store.ReadAllAsync(CancellationToken.None);

        Assert.Equal(4, all.Count);
        Assert.Equal("vm-a", all[0].ComputerName);
        Assert.Equal(PowerState.Running, all[0].PowerState);
        Assert.Equal("vm-b", all[1].ComputerName);
        Assert.Equal(PowerState.Stopped, all[1].PowerState);
        Assert.Equal("vm-a", all[2].ComputerName);
        Assert.Equal(PowerState.Running, all[2].PowerState);
        Assert.Equal("vm-b", all[3].ComputerName);
        Assert.Equal(PowerState.Deallocated, all[3].PowerState);
    }

    [Fact]
    public async Task Append_EmptyCollection_DoesNotCreateFile()
    {
        await _store.AppendAsync(Array.Empty<VmPollRecord>(), CancellationToken.None);
        Assert.False(File.Exists(_tempFile));
    }

    [Fact]
    public async Task Append_WritesHeaderOnlyOnce()
    {
        var now = DateTime.UtcNow;
        await _store.AppendAsync(new[] { MakeRecord(now, PowerState.Running) }, CancellationToken.None);
        await _store.AppendAsync(new[] { MakeRecord(now.AddMinutes(5), PowerState.Stopped) }, CancellationToken.None);

        var lines = await File.ReadAllLinesAsync(_tempFile);

        Assert.Equal(3, lines.Length);
        Assert.Contains("TimestampUtc", lines[0]);
        Assert.Contains("SubscriptionId", lines[0]);
        Assert.DoesNotContain("TimestampUtc", lines[1]);
    }

    [Fact]
    public async Task Append_PreservesDateTimeUtcKind()
    {
        var at = DateTime.SpecifyKind(new DateTime(2026, 4, 14, 10, 30, 0, 123, DateTimeKind.Utc), DateTimeKind.Utc);
        await _store.AppendAsync(new[] { MakeRecord(at, PowerState.Running) }, CancellationToken.None);

        var records = await _store.ReadAllAsync(CancellationToken.None);

        var record = Assert.Single(records);
        Assert.Equal(at, record.TimestampUtc);
    }
}
