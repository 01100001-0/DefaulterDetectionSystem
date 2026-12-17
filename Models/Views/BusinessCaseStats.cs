namespace DefaulterDetectionSystem.Models;

/// <summary>Case counts for the business dashboard, calculated by the database.</summary>
public sealed class BusinessCaseStats
{
    public int Pending { get; set; }
    public int Approved { get; set; }
    public int Rejected { get; set; }
    public int Total => Pending + Approved + Rejected;
    public List<MonthCount> Months { get; set; } = [];

    public sealed class MonthCount
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public int Count { get; set; }
    }
}
