namespace VolunteerHub.Infra.Service;

/// <summary>
/// FR-23 / M91: typed SMTP settings. Credentials must come from user-secrets or environment variables,
/// never from committed appsettings files.
/// </summary>
public sealed class SmtpSettings
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 25;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "VolunteerHub";
    public bool UseSsl { get; set; }

    /// <summary>
    /// Basic validation for fail-fast startup configuration checks.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(Host))
            errors.Add("Smtp:Host is required.");

        if (Port is < 1 or > 65535)
            errors.Add("Smtp:Port must be between 1 and 65535.");

        if (string.IsNullOrWhiteSpace(FromAddress))
            errors.Add("Smtp:FromAddress is required.");
        else if (!FromAddress.Contains('@'))
            errors.Add("Smtp:FromAddress must be a valid email address.");

        var hasUsername = !string.IsNullOrWhiteSpace(Username);
        var hasPassword = !string.IsNullOrWhiteSpace(Password);
        if (hasUsername != hasPassword)
            errors.Add("Smtp:Username and Smtp:Password must both be set, or both be empty (for local test inboxes without auth).");

        return errors;
    }
}
