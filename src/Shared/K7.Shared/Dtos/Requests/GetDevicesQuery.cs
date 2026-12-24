using K7.Server.Domain.Enums;
using OperatingSystem = K7.Server.Domain.Enums.OperatingSystem;

namespace K7.Shared.Dtos.Requests;

public sealed record GetDevicesQuery
{
    public Guid[]? Ids { get; init; }
    public Guid[]? UserIds { get; init; }
    public HashSet<ClientType>? ClientTypes { get; init; }
    public HashSet<DeviceType>? DeviceTypes { get; init; }
    public HashSet<OperatingSystem>? OperatingSystems { get; init; }
    public HashSet<DeviceInstallSource>? InstallSources { get; init; }

    /// <summary>Text looked up in the name, the model, the browser and the users of the device.</summary>
    public string? Search { get; init; }

    /// <summary>Only the native apps older than the server.</summary>
    public bool? OutdatedOnly { get; init; }

    /// <summary>Leaves out the technical devices of share visitors.</summary>
    public bool? ExcludeShareVisitors { get; init; }

    /// <summary>Leaves the playback capabilities empty: a list does not show them.</summary>
    public bool? Compact { get; init; }
    public HashSet<DevicesOrderingOption>? OrderBy { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 10;
}

public enum DevicesOrderingOption
{
    CreatedAsc,
    CreatedDesc,
    LastSeenAsc,
    LastSeenDesc
}
