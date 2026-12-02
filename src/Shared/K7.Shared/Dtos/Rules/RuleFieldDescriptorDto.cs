using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Rules;

public sealed record RuleFieldDescriptorDto
{
    public required string FieldName { get; init; }
    public required string DisplayName { get; init; }
    public required RuleFieldValueType ValueType { get; init; }
    public required IReadOnlyList<RuleOperator> Operators { get; init; }
    public IReadOnlyList<RuleFieldOptionDto>? Options { get; init; }
    public string? ValuePlaceholder { get; init; }
    public string? Group { get; init; }

    /// <summary>
    /// Media families the field applies to. Empty means every media.
    /// A season or an episode counts as <see cref="RuleFieldMediaFamily.Series"/>;
    /// an artist, an album, or a track as <see cref="RuleFieldMediaFamily.Music"/>.
    /// </summary>
    public IReadOnlyList<RuleFieldMediaFamily> MediaFamilies { get; init; } = [];
}

public enum RuleFieldMediaFamily
{
    Movies,
    Series,
    Music,
}

public sealed record RuleFieldOptionDto
{
    public required string Value { get; init; }
    public required string Label { get; init; }
}

public enum RuleFieldValueType
{
    Text,
    Number,
    Date,
    Boolean,
    Select,
    Search,
    Language,
}
