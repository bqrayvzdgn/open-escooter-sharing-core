using System.ComponentModel.DataAnnotations;

namespace EScooterSharing.FlowViewer;

/// <summary>Section <c>FlowViewer</c>.</summary>
internal sealed class FlowViewerOptions
{
    public const string SectionName = "FlowViewer";

    /// <summary>The monolith; the page's calls to <c>/api/...</c> are forwarded here.</summary>
    [Required]
    public Uri? ApiBaseUrl { get; set; }

    [Required]
    public string MqttHost { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int MqttPort { get; set; }

    /// <summary>The Dynamic Security admin, used only to create this tool's own read-only broker user.</summary>
    [Required]
    public string MqttAdminUsername { get; set; } = string.Empty;

    [Required]
    public string MqttAdminPassword { get; set; } = string.Empty;

    /// <summary>How many past entries a page that connects late still receives.</summary>
    [Range(1, 10_000)]
    public int HistorySize { get; set; }

    [Range(typeof(TimeSpan), "00:00:00.100", "00:05:00")]
    public TimeSpan ReconnectDelay { get; set; }
}
