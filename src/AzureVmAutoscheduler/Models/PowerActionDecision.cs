namespace AzureVmAutoscheduler.Models;

public enum PowerActionType
{
    None = 0,
    PowerOff = 1,
    Deallocate = 2
}

public sealed record PowerActionDecision(
    VmSnapshot Vm,
    PowerActionType Action,
    string Reason);
