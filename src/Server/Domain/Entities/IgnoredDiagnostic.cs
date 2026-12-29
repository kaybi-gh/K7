using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities;

/// <summary>
/// An issue an administrator does not want to hear about again, for one element. Only one of the
/// links is set. It goes away with its element.
/// </summary>
public class IgnoredDiagnostic : BaseAuditableEntity
{
    public required DiagnosticIssue Issue { get; set; }

    public Guid? MediaId { get; set; }
    public BaseMedia? Media { get; set; }
    public Guid? PersonId { get; set; }
    public Person? Person { get; set; }
    public Guid? IndexedFileId { get; set; }
    public IndexedFile? IndexedFile { get; set; }

    /// <summary>With <see cref="Path"/>: a folder that cannot be read. Each scan writes its issue again, under another id.</summary>
    public Guid? LibraryId { get; set; }
    public Library? Library { get; set; }
    public string? Path { get; set; }
}
