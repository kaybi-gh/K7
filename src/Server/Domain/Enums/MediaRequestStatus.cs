namespace K7.Server.Domain.Enums;

public enum MediaRequestStatus
{
    /// <summary>Waits for an administrator.</summary>
    Pending = 1,

    /// <summary>Accepted. The title is on its way, or an administrator adds it by hand.</summary>
    Approved = 2,

    Declined = 3,

    /// <summary>The title is in the catalog.</summary>
    Available = 4,

    /// <summary>The service that should fetch the title refused the request.</summary>
    Failed = 5
}
