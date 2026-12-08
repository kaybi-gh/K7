namespace K7.Shared.Dtos.Diagnostics;

public sealed class ClientDiagnosticReportPayload
{
    public string ClientVersion { get; set; } = "";
    public string Platform { get; set; } = "";
    public string OperatingSystem { get; set; } = "";
    public string Locale { get; set; } = "";
    public string Screen { get; set; } = "";
    public string ConfigJson { get; set; } = "";
    public string ClientLog { get; set; } = "";
    public string? AuthLog { get; set; }
    public string? JsExceptionsLog { get; set; }
    public string? PlaybackJson { get; set; }
    public bool IncludesPlayback { get; set; }
    public Guid? DeviceId { get; set; }

    /// <summary>False returns the device zip without storing it on the server.</summary>
    public bool Store { get; set; } = true;
}

public sealed class ClientDiagnosticReportListItemDto
{
    public Guid Id { get; set; }
    public string UserName { get; set; } = "";
    public string? DeviceName { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string ClientVersion { get; set; } = "";
    public string Platform { get; set; } = "";
    public bool IncludesPlayback { get; set; }
    public long SizeBytes { get; set; }
}

public sealed class DiagnosticReportFileDto
{
    public string FileName { get; set; } = "";
    public byte[] Bytes { get; set; } = [];

    /// <summary>The id of the report the server kept. Null when it was not stored.</summary>
    public Guid? ReportId { get; set; }
}

/// <summary>What the server answers when it keeps a report and the client only needs its id.</summary>
public sealed class ClientDiagnosticReportReceiptDto
{
    public Guid Id { get; set; }
}
