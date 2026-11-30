namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Device-local HDMI auto frame rate, three choices:
/// off, SCALE_ON_DEVICE (keep panel size), SCALE_ON_TV (HDMI size closest to the file).
/// </summary>
public enum HdmiAutoFrameRateMode
{
    Disabled,
    ScaleOnDevice,
    ScaleOnTv
}

public static class HdmiAutoFrameRatePolicy
{
    public const string Disabled = "disabled";
    public const string ScaleOnDevice = "device";
    public const string ScaleOnTv = "tv";

    public static HdmiAutoFrameRateMode? TryParse(string? stored) => stored?.Trim().ToLowerInvariant() switch
    {
        Disabled => HdmiAutoFrameRateMode.Disabled,
        ScaleOnDevice => HdmiAutoFrameRateMode.ScaleOnDevice,
        ScaleOnTv => HdmiAutoFrameRateMode.ScaleOnTv,
        _ => null
    };

    public static string Persist(HdmiAutoFrameRateMode mode) => mode switch
    {
        HdmiAutoFrameRateMode.ScaleOnDevice => ScaleOnDevice,
        HdmiAutoFrameRateMode.ScaleOnTv => ScaleOnTv,
        _ => Disabled
    };

    /// <summary>
    /// Off on every device. 24 Hz HDMI switches hitch on several HALs, and a stored
    /// choice (device or tv) is still honored by <see cref="Resolve"/>.
    /// </summary>
    public static HdmiAutoFrameRateMode DefaultForDevice(
        bool isTelevision,
        string? manufacturer,
        string? model)
    {
        _ = isTelevision;
        _ = manufacturer;
        _ = model;
        return HdmiAutoFrameRateMode.Disabled;
    }

    public static HdmiAutoFrameRateMode Resolve(
        string? stored,
        bool isTelevision,
        string? manufacturer,
        string? model) =>
        TryParse(stored) ?? DefaultForDevice(isTelevision, manufacturer, model);
}
