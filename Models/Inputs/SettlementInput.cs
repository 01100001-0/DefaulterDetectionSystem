namespace DefaulterDetectionSystem.Models;

/// <summary>
/// A payment update. The business says how much has been paid in total; the status (Active, Partially paid, Cleared)
/// is worked out from that amount, so the two can never disagree.
/// </summary>
public sealed class SettlementInput
{
    public Guid CaseId { get; set; }
    /// <summary>Total paid so far, between 0 and the original amount. Ignored when MarkFullyPaid is set.</summary>
    public decimal? AmountPaid { get; set; }
    public bool MarkFullyPaid { get; set; }
    public string? Note { get; set; }
    /// <summary>The case version the page was showing; a newer one means somebody else changed it meanwhile.</summary>
    public long? Version { get; set; }
}
