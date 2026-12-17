namespace DefaulterDetectionSystem.Models;

/// <summary>Longest allowed text per kind of field. 06_sessions_and_limits.sql enforces the same numbers.</summary>
public static class FieldLimits
{
    public const int PersonName = 100;
    public const int BusinessName = 150;
    public const int Registration = 60;
    public const int Phone = 40;
    public const int Address = 300;
    public const int City = 100;
    public const int Product = 150;
    public const int Category = 100;
    public const int Invoice = 60;
    public const int ContactAttempts = 500;
    public const int Description = 2000;
    public const int Reason = 500;
    public const int FileName = 150;
    public const decimal Amount = 1_000_000_000m;
}
