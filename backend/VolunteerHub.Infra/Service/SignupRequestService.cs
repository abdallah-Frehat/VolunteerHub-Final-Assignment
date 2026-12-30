using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service;

public class SignupRequestService(
    AppDbContext db,
    ICurrentUser currentUser,
    IEventOwnershipGuard ownershipGuard) : ISignupRequestService
{
    private const int MaxPageSize = 50;

    private static readonly string[] Statuses =
    [
        ShiftSignupStatuses.Pending,
        ShiftSignupStatuses.Approved,
        ShiftSignupStatuses.Rejected,
        ShiftSignupStatuses.Cancelled,
        ShiftSignupStatuses.Attended,
        ShiftSignupStatuses.NoShow
    ];

    public async Task<IReadOnlyList<EventWithPendingSignupsDto>> GetEventsWithPendingAsync()
    {
        return await ManagedSignups()
            .Where(signup =>
                signup.Status == ShiftSignupStatuses.Pending &&
                signup.Shift!.Event!.Status == "Published")
            .GroupBy(signup => new
            {
                signup.Shift!.EventId,
                signup.Shift.Event!.Title,
                signup.Shift.Event.StartDate
            })
            .OrderBy(group => group.Key.StartDate)
            .ThenBy(group => group.Key.EventId)
            .Select(group => new EventWithPendingSignupsDto(
                group.Key.EventId,
                group.Key.Title,
                group.Key.StartDate,
                group.Count()))
            .ToListAsync();
    }

    public async Task<PageResult<SignupRequestDto>> GetRequestsAsync(
        string? status, int? eventId, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = ManagedSignups();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var wanted = Statuses.FirstOrDefault(known =>
                    string.Equals(known, status.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new BadRequestException($"'{status}' is not a sign-up status.");
            query = query.Where(signup => signup.Status == wanted);
        }

        if (eventId.HasValue)
        {
            // Checks event existence (404) and coordinator ownership / admin access (403).
            await ownershipGuard.EnsureOwnerAsync(eventId.Value);
            query = query.Where(signup => signup.Shift!.EventId == eventId.Value);
        }

        var total = await query.CountAsync();

        // What still needs a decision comes first.
        var rows = await query
            .OrderBy(signup => signup.Status == ShiftSignupStatuses.Pending ? 0 : 1)
            .ThenByDescending(signup => signup.SignedUpAt)
            .ThenByDescending(signup => signup.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(signup => new
            {
                Signup = signup,
                VolunteerName = signup.User!.FullName,
                VolunteerEmail = signup.User.Email,
                Shift = signup.Shift!,
                EventTitle = signup.Shift!.Event!.Title,
                EventStatus = signup.Shift.Event.Status,
                Occupied = signup.Shift.ShiftSignups.Count(other =>
                    other.Status == ShiftSignupStatuses.Approved ||
                    other.Status == ShiftSignupStatuses.Attended)
            })
            .ToListAsync();

        var volunteerIds = rows.Select(row => row.Signup.UserId).Distinct().ToList();
        var skills = (await db.VolunteerProfiles
                .AsNoTracking()
                .Where(profile => volunteerIds.Contains(profile.UserId))
                .SelectMany(profile => profile.VolunteerSkills, (profile, link) => new
                {
                    profile.UserId,
                    link.Skill!.Name
                })
                .ToListAsync())
            .ToLookup(skill => skill.UserId, skill => skill.Name);

        var items = rows
            .Select(row => new SignupRequestDto(
                row.Signup.Id,
                row.Signup.Status,
                row.Signup.SignedUpAt,
                row.Signup.DecisionReason,
                row.Signup.UserId,
                row.VolunteerName,
                row.VolunteerEmail,
                skills[row.Signup.UserId].Order().ToList(),
                row.Shift.EventId,
                row.EventTitle,
                row.EventStatus,
                row.Shift.Id,
                row.Shift.Title,
                row.Shift.StartTime,
                row.Shift.EndTime,
                row.Shift.Capacity,
                ShiftCapacityCalculator.PlacesLeft(row.Shift.Capacity, row.Occupied)))
            .ToList();

        return new PageResult<SignupRequestDto>(items, page, pageSize, total);
    }

    private IQueryable<ShiftSignup> ManagedSignups()
    {
        var signups = db.ShiftSignups.AsNoTracking();
        if (string.Equals(currentUser.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return signups;
        }

        var userId = currentUser.UserId;
        return signups.Where(signup => signup.Shift!.Event!.CoordinatorId == userId);
    }
}
