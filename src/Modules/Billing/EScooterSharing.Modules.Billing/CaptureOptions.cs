using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.Modules.Billing;

/// <summary>The capture job; bound from <c>Billing:Capture</c>.</summary>
internal sealed class CaptureOptions
{
    public const string SectionName = "Billing:Capture";

    /// <summary>How often the job looks for due captures.</summary>
    [Range(typeof(TimeSpan), "00:00:00.010", "00:01:00")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How many captures one pass handles at most.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 50;

    /// <summary>The wait after the first unanswered attempt; it doubles from there.</summary>
    [Range(typeof(TimeSpan), "00:00:00.010", "01:00:00")]
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    [Range(typeof(TimeSpan), "00:00:00.010", "1.00:00:00")]
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(10);
}
