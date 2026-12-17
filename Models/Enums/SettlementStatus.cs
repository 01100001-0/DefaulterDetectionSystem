namespace DefaulterDetectionSystem.Models;

/// <summary>Payment state of an approved case. History is kept for every change.</summary>
public enum SettlementStatus { Active, PartiallyPaid, Cleared }
