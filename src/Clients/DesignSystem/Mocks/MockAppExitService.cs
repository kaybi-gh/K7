using K7.Clients.Shared.Interfaces;

namespace K7.Clients.DesignSystem.Mocks;

public sealed class MockAppExitService : IAppExitService
{
    public bool CanExit => true;

    public void Exit()
    {
    }
}
