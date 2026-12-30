namespace K7.Clients.Shared.UI.Helpers;

/// <summary>The icon of each tone, the same in a callout (K7Alert) and in a snackbar.</summary>
public static class SeverityIcon
{
    public static string For(K7Severity severity) => severity switch
    {
        K7Severity.Success => Phosphor.CheckCircle,
        K7Severity.Error => Phosphor.WarningCircle,
        K7Severity.Warning => Phosphor.Warning,
        K7Severity.Info => Phosphor.Info,
        _ => Phosphor.Bell
    };
}
