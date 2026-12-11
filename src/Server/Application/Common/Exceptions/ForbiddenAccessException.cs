namespace K7.Server.Application.Common.Exceptions;

public class ForbiddenAccessException : Exception
{
    public ForbiddenAccessException() : base() { }

    /// <summary>A refusal whose reason the client may show: <paramref name="code"/> goes in the detail of the problem.</summary>
    public ForbiddenAccessException(string code) : base(code) => Code = code;

    /// <summary>The reason of the refusal, sent as the detail of the problem. Null tells nothing.</summary>
    public string? Code { get; }
}
