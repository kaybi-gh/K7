using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Domain.Settings;

namespace K7.Server.Application.UnitTests.Common.Settings;

/// <summary>Setting stores that keep string values in memory, behind the real inheritance.</summary>
internal sealed class InMemorySettings
{
    private readonly Dictionary<(Guid, string), string> _owned = [];
    private readonly Dictionary<string, string> _server = [];

    public InMemorySettings()
    {
        UserSettings = Substitute.For<IUserSettingsService>();
        UserSettings.GetAsync(Arg.Any<Guid>(), Arg.Any<SettingKey<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => _owned.GetValueOrDefault((call.Arg<Guid>(), call.Arg<SettingKey<string>>().Name)));
        UserSettings.When(s => s.SetAsync(Arg.Any<Guid>(), Arg.Any<SettingKey<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()))
            .Do(call => _owned[(call.Arg<Guid>(), call.Arg<SettingKey<string>>().Name)] = call.ArgAt<string>(2));
        UserSettings.When(s => s.RemoveAsync(Arg.Any<Guid>(), Arg.Any<SettingKey<string>>(), Arg.Any<CancellationToken>()))
            .Do(call => _owned.Remove((call.Arg<Guid>(), call.Arg<SettingKey<string>>().Name)));

        SharedProfileSettings = Substitute.For<ISharedProfileSettingsService>();
        SharedProfileSettings.GetAsync(Arg.Any<Guid>(), Arg.Any<SettingKey<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => _owned.GetValueOrDefault((call.Arg<Guid>(), call.Arg<SettingKey<string>>().Name)));
        SharedProfileSettings.When(s => s.SetAsync(Arg.Any<Guid>(), Arg.Any<SettingKey<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()))
            .Do(call => _owned[(call.Arg<Guid>(), call.Arg<SettingKey<string>>().Name)] = call.ArgAt<string>(2));

        ServerSettings = Substitute.For<IServerSettingsService>();
        ServerSettings.GetAsync(Arg.Any<SettingKey<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => _server.GetValueOrDefault(call.Arg<SettingKey<string>>().Name));
        ServerSettings.When(s => s.SetAsync(Arg.Any<SettingKey<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()))
            .Do(call => _server[call.Arg<SettingKey<string>>().Name] = call.ArgAt<string>(1));

        Inherited = new InheritedSettingsService(UserSettings, SharedProfileSettings, ServerSettings);
    }

    public IUserSettingsService UserSettings { get; }

    public ISharedProfileSettingsService SharedProfileSettings { get; }

    public IServerSettingsService ServerSettings { get; }

    public IInheritedSettingsService Inherited { get; }

    public void SetServer<T>(InheritedSettingsSection<T> section, T settings, Guid? libraryId = null)
        where T : class, new() =>
        _server[section.ServerKeyFor(libraryId).Name] = section.Write(settings).ToJsonString();

    public void SetOwn(Guid ownerId, SettingKey<string> key, string json) => _owned[(ownerId, key.Name)] = json;

    public string? Own(Guid ownerId, SettingKey<string> key) => _owned.GetValueOrDefault((ownerId, key.Name));
}
