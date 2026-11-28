using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Users;

namespace K7.Server.Domain.Entities;

public class ClientDiagnosticArchive : BaseEntity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public Guid? DeviceId { get; set; }
    public Device? Device { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public long SizeBytes { get; set; }
    public string ClientVersion { get; set; } = "";
    public string Platform { get; set; } = "";
    public bool IncludesPlayback { get; set; }
    public string ClientZipRelativePath { get; set; } = "";
    public string ServerZipRelativePath { get; set; } = "";
}
