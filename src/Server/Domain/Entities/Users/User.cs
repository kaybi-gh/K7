using System.ComponentModel.DataAnnotations.Schema;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Federation;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Entities.Restrictions;

namespace K7.Server.Domain.Entities.Users;

public class User : BaseAuditableEntity
{
    public string? IdentityUserId { get; set; }
    public bool IsActive { get; set; } = true;
    public string? DisplayName { get; set; }
    public string? PinHash { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>Last time the account used the server. Null when it is not known.</summary>
    public DateTimeOffset? LastSeen { get; set; }
    public Guid? ContentRestrictionProfileId { get; set; }
    public ContentRestrictionProfile? ContentRestrictionProfile { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public bool AgeRestrictionEnabled { get; set; }
    public bool HideUnratedTitles { get; set; } = true;

    public Guid? PeerServerId { get; set; }
    public PeerServer? PeerServer { get; set; }
    public Guid? OriginUserId { get; set; }

    public IList<UserRating> Ratings { get; set; } = [];
    public IList<Device> Devices { get; set; } = [];
    public IList<UserCapabilityOverride> CapabilityOverrides { get; set; } = [];
    public IList<UserLibraryExclusion> LibraryExclusions { get; set; } = [];
    public IList<UserMediaExclusion> MediaExclusions { get; set; } = [];

    /// <summary>Accounts allowed to open a session for this one. Empty when the account is not managed.</summary>
    public IList<UserGuardian> Guardians { get; set; } = [];

    [NotMapped] public string? Email { get; set; }
    [NotMapped] public string? UserName { get; set; }
    [NotMapped] public string Role { get; set; } = "Guest";

    public bool IsVirtualUser => PeerServerId is not null;
}
