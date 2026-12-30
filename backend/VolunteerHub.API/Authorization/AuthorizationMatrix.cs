using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using VolunteerHub.Core.Entities;

namespace VolunteerHub.API.Authorization;


// Shared authorization policy names. Controllers must use these names instead of
// repeating role strings.
public static class AuthorizationPolicies
{
    public const string AdminOnly = "AdminOnly";
    public const string VolunteerOnly = "VolunteerOnly";
    public const string EventStaff = "EventStaff";
    public const string AuthenticatedUser = "AuthenticatedUser";
}


// Operation names copied from the permissions matrix in Section 2 of the
// VolunteerHub Final Project Brief.

public static class AuthorizationOperations
{
    public const string BrowsePublishedEvents = "Browse published events";
    public const string RegisterLoginEditOwnProfile = "Register, log in, edit own profile";
    public const string SignUpOrCancelOwnSignup = "Sign up for a shift / cancel own sign-up";
    public const string ManageEventsAndShifts = "Create, edit, publish, cancel events and shifts";
    public const string ApproveOrRejectSignups = "Approve or reject sign-ups";
    public const string ShowQrOrMarkAttendance = "Show a shift QR code / mark attendance manually";
    public const string ViewVolunteersAndProfiles = "View volunteer list and profiles";
    public const string ManageSkills = "Manage skills list";
    public const string ManageUsersAndAssignRoles = "Manage users and assign roles";
    public const string Dashboard = "Dashboard";
    public const string ExportReports = "Export reports";
}


// Metadata for one row of the Brief permissions matrix.
public sealed record OperationAuthorization(
    string Operation,
    string? PolicyName,
    IReadOnlyList<string> AllowedRoles,
    string AnonymousAccess,
    bool RequiresOwnership,
    bool RequiresDataScoping,
    string Notes);


// Central role authorization matrix for the API layer
// Visitor is represented by "AnonymousAccess" the three authenticated
// roles are represented by "AllowedRoles"

public static class RoleAuthorizationMatrix
{
    public static readonly IReadOnlyList<OperationAuthorization> Operations =
    [
        new OperationAuthorization(
            AuthorizationOperations.BrowsePublishedEvents,
            PolicyName: null,
            AllowedRoles: [Roles.Admin, Roles.Coordinator, Roles.Volunteer],
            AnonymousAccess: "Yes",
            RequiresOwnership: false,
            RequiresDataScoping: false,
            Notes: "Public endpoint. Published events only."),

        new OperationAuthorization(
            AuthorizationOperations.RegisterLoginEditOwnProfile,
            AuthorizationPolicies.AuthenticatedUser,
            [Roles.Admin, Roles.Coordinator, Roles.Volunteer],
            AnonymousAccess: "Register only",
            RequiresOwnership: false,
            RequiresDataScoping: false,
            Notes: "Register and login are public; edit own profile requires an authenticated caller."),

        new OperationAuthorization(
            AuthorizationOperations.SignUpOrCancelOwnSignup,
            AuthorizationPolicies.VolunteerOnly,
            [Roles.Volunteer],
            AnonymousAccess: "No",
            RequiresOwnership: false,
            RequiresDataScoping: false,
            Notes: "Volunteer only. Admin and Coordinator are not allowed by the Brief."),

        new OperationAuthorization(
            AuthorizationOperations.ManageEventsAndShifts,
            AuthorizationPolicies.EventStaff,
            [Roles.Coordinator, Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: true,
            RequiresDataScoping: false,
            Notes: "Coordinator may act only on own events; Admin may act on all events. Use IEventOwnershipGuard."),

        new OperationAuthorization(
            AuthorizationOperations.ApproveOrRejectSignups,
            AuthorizationPolicies.EventStaff,
            [Roles.Coordinator, Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: true,
            RequiresDataScoping: false,
            Notes: "Coordinator may act only on signups for own events; Admin may act on all. Use IEventOwnershipGuard."),

        new OperationAuthorization(
            AuthorizationOperations.ShowQrOrMarkAttendance,
            AuthorizationPolicies.EventStaff,
            [Roles.Coordinator, Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: true,
            RequiresDataScoping: false,
            Notes: "QR display and manual attendance are restricted to the event owner or Admin. Use IEventOwnershipGuard."),

        new OperationAuthorization(
            AuthorizationOperations.ViewVolunteersAndProfiles,
            AuthorizationPolicies.EventStaff,
            [Roles.Coordinator, Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: false,
            RequiresDataScoping: true,
            Notes: "Coordinator sees volunteers in own events; Admin sees all. Scope collection queries by CoordinatorId."),

        new OperationAuthorization(
            AuthorizationOperations.ManageSkills,
            AuthorizationPolicies.AdminOnly,
            [Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: false,
            RequiresDataScoping: false,
            Notes: "Admin only."),

        new OperationAuthorization(
            AuthorizationOperations.ManageUsersAndAssignRoles,
            AuthorizationPolicies.AdminOnly,
            [Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: false,
            RequiresDataScoping: false,
            Notes: "Admin only."),

        new OperationAuthorization(
            AuthorizationOperations.Dashboard,
            AuthorizationPolicies.AuthenticatedUser,
            [Roles.Volunteer, Roles.Coordinator, Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: false,
            RequiresDataScoping: true,
            Notes: "Volunteer sees own hours only; Coordinator sees own events; Admin sees full dashboard."),

        new OperationAuthorization(
            AuthorizationOperations.ExportReports,
            AuthorizationPolicies.EventStaff,
            [Roles.Coordinator, Roles.Admin],
            AnonymousAccess: "No",
            RequiresOwnership: false,
            RequiresDataScoping: true,
            Notes: "Coordinator exports own events only; Admin exports all.")
    ];

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> RolesByPolicy =
        new Dictionary<string, IReadOnlyList<string>>
        {
            [AuthorizationPolicies.AdminOnly] = [Roles.Admin],
            [AuthorizationPolicies.VolunteerOnly] = [Roles.Volunteer],
            [AuthorizationPolicies.EventStaff] = [Roles.Coordinator, Roles.Admin],
            [AuthorizationPolicies.AuthenticatedUser] = [Roles.Admin, Roles.Coordinator, Roles.Volunteer]
        };

    
// Registers all shared policies and the M20/M47 authorization result handler.
    
    public static IServiceCollection AddVolunteerHubAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            foreach (var (policyName, roles) in RolesByPolicy)
            {
                options.AddPolicy(policyName, policy => policy.RequireRole(roles));
            }
        });

        services.AddSingleton<IAuthorizationMiddlewareResultHandler, M20AuthorizationMiddlewareResultHandler>();

        return services;
    }
}
