namespace VolunteerHub.Infra.Service;

/// <summary>
/// The seeded accounts use a domain that belongs to somebody else, so no email may go there.
/// They still sign in and receive in-app notifications.
/// </summary>
public static class DemoAccounts
{
    private const string Domain = "@volunteerhub.com";

    public static bool Owns(string email) =>
        email.Trim().EndsWith(Domain, StringComparison.OrdinalIgnoreCase);
}
