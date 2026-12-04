namespace BlazorDX.Demo.Client.TicketDesk;

/// <summary>Maps ITIL enums to display labels and badge variants.</summary>
public static class ItilUi
{
    public static string TypeLabel(RecordType t) => t switch
    {
        RecordType.ServiceRequest => "Service Request",
        _ => t.ToString(),
    };

    public static string TypePrefix(RecordType t) => t switch
    {
        RecordType.Incident => "INC",
        RecordType.ServiceRequest => "REQ",
        RecordType.Problem => "PRB",
        RecordType.Change => "CHG",
        _ => "REC",
    };

    public static string StateLabel(ServiceState s) => s switch
    {
        ServiceState.InProgress => "In Progress",
        ServiceState.OnHold => "On Hold",
        _ => s.ToString(),
    };

    public static string PriorityLabel(Priority p) => p switch
    {
        Priority.Critical => "P1 Critical",
        Priority.High => "P2 High",
        Priority.Moderate => "P3 Moderate",
        Priority.Low => "P4 Low",
        Priority.Planning => "P5 Planning",
        _ => p.ToString(),
    };

    /// <summary>The DxBadge variant: colour only for a state that needs attention.</summary>
    public static string SlaVariant(Ticket t) => t.SlaBreached ? "danger" : t.SlaAtRisk ? "warning" : "default";

    /// <inheritdoc cref="SlaVariant"/>
    public static string CiVariant(CiHealth h) => h switch
    {
        CiHealth.Down => "danger",
        CiHealth.Degraded => "warning",
        _ => "default",
    };

    public static string SlaLabel(Ticket t) => t.IsResolved ? "Met" : t.SlaBreached ? "Breached" : t.SlaAtRisk ? "At risk" : "On track";

    public static readonly RecordType[] Types =
        { RecordType.Incident, RecordType.ServiceRequest, RecordType.Problem, RecordType.Change };

    public static readonly Priority[] Priorities =
        { Priority.Critical, Priority.High, Priority.Moderate, Priority.Low, Priority.Planning };
}
