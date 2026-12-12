using System.Globalization;
using Microsoft.Data.Sqlite;

namespace K7.Clients.MAUI.Data;

/// <summary>
/// Reads and writes values in the format EF Core used for the existing SQLite files, so a
/// database created before the move to Microsoft.Data.Sqlite keeps working: Guid as upper-case
/// TEXT, DateTimeOffset as round-trip ("O") TEXT, enum and bool as INTEGER.
/// </summary>
internal static class SqliteValues
{
    public static object ToDb(Guid value) => value.ToString().ToUpperInvariant();

    public static object ToDb(Guid? value) => value is { } guid ? ToDb(guid) : DBNull.Value;

    public static object ToDb(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);

    public static object ToDb(DateTimeOffset? value) => value is { } date ? ToDb(date) : DBNull.Value;

    public static object ToDb(string? value) => value is null ? DBNull.Value : value;

    public static object ToDb(int? value) => value is { } number ? number : DBNull.Value;

    public static object ToDb(bool value) => value ? 1 : 0;

    public static Guid GetGuid(SqliteDataReader reader, int ordinal) =>
        Guid.Parse(reader.GetString(ordinal));

    public static Guid? GetNullableGuid(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : GetGuid(reader, ordinal);

    public static DateTimeOffset GetDateTimeOffset(SqliteDataReader reader, int ordinal) =>
        DateTimeOffset.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    public static DateTimeOffset? GetNullableDateTimeOffset(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : GetDateTimeOffset(reader, ordinal);

    public static string? GetNullableString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    public static int? GetNullableInt32(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);

    public static void Add(SqliteCommand command, string name, object value) =>
        command.Parameters.AddWithValue(name, value);
}
