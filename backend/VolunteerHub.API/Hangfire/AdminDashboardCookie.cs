namespace VolunteerHub.API.Hangfire;

/// <summary>
/// Shared names for the browser cookie used to authenticate the Hangfire dashboard.
/// </summary>
public static class AdminDashboardCookie
{
    public const string Name = "hf_token";
    public const string Path = "/hangfire";
}
