namespace RaceDay.Shared.Domain.Exceptions;

public class DomainException : Exception
{
    public DomainException(string message) : base(message)
    {
    }

    /// <param name="code">Stable machine-readable code returned as <c>code</c> next to <c>error</c>, for clients that react to one case.</param>
    public DomainException(string message, string code) : base(message)
    {
        Code = code;
    }

    public string? Code { get; }
}
