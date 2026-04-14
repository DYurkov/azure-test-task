using System.Globalization;
using CsvHelper.Configuration;
using CsvHelper.Configuration.Attributes;

namespace AzureVmAutoscheduler.Models;

public sealed class VmPollRecord
{
    [Index(0)]
    [Name("TimestampUtc")]
    public DateTime TimestampUtc { get; set; }

    [Index(1)]
    [Name("SubscriptionId")]
    public string SubscriptionId { get; set; } = string.Empty;

    [Index(2)]
    [Name("ResourceGroup")]
    public string ResourceGroup { get; set; } = string.Empty;

    [Index(3)]
    [Name("ComputerName")]
    public string ComputerName { get; set; } = string.Empty;

    [Index(4)]
    [Name("Autoshutdown")]
    public bool Autoshutdown { get; set; }

    [Index(5)]
    [Name("PowerState")]
    public PowerState PowerState { get; set; }

    public string VmKey => $"{SubscriptionId}/{ResourceGroup}/{ComputerName}";

    public static VmPollRecord From(VmSnapshot snapshot, DateTime timestampUtc) => new()
    {
        TimestampUtc = timestampUtc,
        SubscriptionId = snapshot.SubscriptionId,
        ResourceGroup = snapshot.ResourceGroup,
        ComputerName = snapshot.Name,
        Autoshutdown = snapshot.IsAutoshutdownEnabled,
        PowerState = snapshot.PowerState
    };
}

public sealed class VmPollRecordMap : ClassMap<VmPollRecord>
{
    public VmPollRecordMap()
    {
        var timestamp = Map(m => m.TimestampUtc).Name("TimestampUtc");
        timestamp.TypeConverterOption.Format("O");
        timestamp.TypeConverterOption.DateTimeStyles(DateTimeStyles.RoundtripKind);

        Map(m => m.SubscriptionId).Name("SubscriptionId");
        Map(m => m.ResourceGroup).Name("ResourceGroup");
        Map(m => m.ComputerName).Name("ComputerName");
        Map(m => m.Autoshutdown).Name("Autoshutdown");
        Map(m => m.PowerState).Name("PowerState");
    }
}
