namespace K7.Clients.MAUI.Services;

/// <summary>
/// System picture-in-picture for the native video session.
/// Android and Apple use the platform window. Desktop hosts have no system picture-in-picture.
/// </summary>
public interface IPictureInPictureService
{
    event Action<bool>? IsActiveChanged;

    bool IsSupported { get; }

    bool IsActive { get; }

    bool TryEnter();

    bool TryExit();
}
