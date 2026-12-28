namespace K7.Clients.Shared.Interfaces;

public interface IAppExitService
{
    /// <summary>Whether K7 can close itself here: not in a browser, nor on iOS.</summary>
    bool CanExit { get; }

    void Exit();
}
