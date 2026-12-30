namespace VolunteerHub.Core.Exceptions;

/// <summary>
/// General-purpose HTTP error used when a status-specific domain exception
/// does not exist yet. Status-specific exceptions can derive from
/// <see cref="DomainException"/> without changing the global handler.
/// </summary>
public sealed class HttpErrorException : DomainException
{
    public HttpErrorException(int statusCode, string title, string message)
        : base(ValidateStatusCode(statusCode), title, message)
    {
    }

    private static int ValidateStatusCode(int statusCode)
    {
        if (!IsSupportedStatusCode(statusCode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(statusCode),
                statusCode,
                "Unsupported HTTP status code.");
        }

        return statusCode;
    }
}
