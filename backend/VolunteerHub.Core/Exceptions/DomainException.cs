namespace VolunteerHub.Core.Exceptions;

public abstract class DomainException : Exception
{
    // HTTP client-error statuses supported by Mission 20: 400, 401, 403, 404, 409.
    private static readonly HashSet<int> SupportedStatusCodes = [400, 401, 403, 404, 409];

    protected DomainException(int statusCode, string title, string message) : base(message)
    {
        StatusCode = statusCode;
        Title = title;
    }

    public int StatusCode { get; }

    public string Title { get; }

    public static bool IsSupportedStatusCode(int statusCode) =>
        SupportedStatusCodes.Contains(statusCode);
}
