namespace K7.Shared;

public static class PagingHeaders
{
    /// <summary>
    /// Number of results of a paged list. Its presence also tells a client that the server applied
    /// every filter it was sent: a server that predates them ignores them and leaves it out.
    /// </summary>
    public const string TotalCount = "X-Total-Count";
}
