namespace DefaulterDetectionSystem.Models;

/// <summary>One page of a list. The database skips and takes; only this page is loaded into memory.</summary>
public sealed class PagedResult<T>
{
    public const int DefaultPageSize = 25;

    public List<T> Items { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = DefaultPageSize;
    public int PageCount => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));

    /// <summary>Reads ?page= safely: anything that is not a sensible page number becomes page 1.</summary>
    public static int ParsePage(string? value) => int.TryParse(value, out var page) && page is >= 1 and <= 100_000 ? page : 1;
}
