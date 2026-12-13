using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.UI.Serialization;

namespace K7.Clients.Shared.UI.Helpers;

public sealed class SettingsFormTracker<T> where T : class
{
    private readonly JsonTypeInfo<T> _typeInfo;
    private string? _savedJson;

    /// <summary>
    /// <paramref name="typeInfo"/> defaults to the entry of <typeparamref name="T"/> in
    /// SettingsFormJsonContext (camelCase, nulls left out), where every form state of the app is listed.
    /// </summary>
    public SettingsFormTracker(JsonTypeInfo<T>? typeInfo = null)
    {
        _typeInfo = typeInfo
            ?? SettingsFormJsonContext.Default.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
            ?? throw new InvalidOperationException($"{typeof(T).Name} is missing from SettingsFormJsonContext.");
    }

    public void Capture(T state) => _savedJson = Serialize(state);

    /// <summary>
    /// Serialized form of <paramref name="state"/>, comparable with ordinal equality. Take it
    /// before an async save and hand it to <see cref="CaptureSnapshot"/> afterwards, so edits made
    /// while the save was in flight still count as dirty.
    /// </summary>
    public string Snapshot(T state) => Serialize(state);

    /// <summary>Marks a snapshot from <see cref="Snapshot"/> as the saved state.</summary>
    public void CaptureSnapshot(string snapshot) => _savedJson = snapshot;

    public bool IsDirty(T state) =>
        _savedJson is null || !string.Equals(_savedJson, Serialize(state), StringComparison.Ordinal);

    public T Restore()
    {
        if (_savedJson is null)
            throw new InvalidOperationException("No saved snapshot to restore.");

        return Deserialize(_savedJson);
    }

    private string Serialize(T state) => JsonSerializer.Serialize(state, _typeInfo);

    private T Deserialize(string json) =>
        JsonSerializer.Deserialize(json, _typeInfo)
        ?? throw new InvalidOperationException("Failed to deserialize settings snapshot.");
}
