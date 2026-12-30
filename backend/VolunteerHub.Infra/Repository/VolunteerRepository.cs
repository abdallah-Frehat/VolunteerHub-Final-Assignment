using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Volunteers;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository;

public class VolunteerRepository(AppDbContext db) : IVolunteerRepository
{
    public async Task<PageResult<VolunteerListItemDto>> GetPagedAsync(
        string? search,
        string? city,
        int? skillId,
        int page,
        int pageSize,
        int? coordinatorScopeUserId = null)
    {
        var query = db.Users
            .AsNoTracking()
            .Where(u => u.Role!.Name == Roles.Volunteer);

        if (coordinatorScopeUserId.HasValue)
        {
            var coordinatorId = coordinatorScopeUserId.Value;
            query = query.Where(u =>
                db.ShiftSignups.Any(signup =>
                    signup.UserId == u.Id &&
                    signup.Shift != null &&
                    signup.Shift.Event != null &&
                    signup.Shift.Event.CoordinatorId == coordinatorId));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(u =>
                EF.Functions.ILike(u.FullName, term) ||
                EF.Functions.ILike(u.Email, term));
        }

        if (!string.IsNullOrWhiteSpace(city))
            query = query.Where(u =>
                u.VolunteerProfile != null && u.VolunteerProfile.City == city);

        if (skillId.HasValue)
            query = query.Where(u =>
                u.VolunteerProfile != null &&
                db.VolunteerSkills.Any(vs =>
                    vs.VolunteerProfileId == u.VolunteerProfile.Id &&
                    vs.SkillId == skillId));

        var total = await query.CountAsync();

        var items = await query
            .OrderBy(u => u.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new VolunteerListItemDto(
                u.Id,
                u.FullName,
                u.Email,
                u.PhoneNumber,
                u.VolunteerProfile != null ? u.VolunteerProfile.City : null,
                u.VolunteerProfile != null ? u.VolunteerProfile.TotalHours : 0,
                u.IsActive))
            .ToListAsync();

        return new PageResult<VolunteerListItemDto>(items, page, pageSize, total);
    }

    public async Task<VolunteerDetailDto?> GetDetailAsync(int userId, int? coordinatorScopeUserId = null)
    {
        var query = db.Users
            .AsNoTracking()
            .Include(u => u.VolunteerProfile)
            .Where(u => u.Id == userId && u.Role!.Name == Roles.Volunteer);

        if (coordinatorScopeUserId.HasValue)
        {
            var coordinatorId = coordinatorScopeUserId.Value;
            query = query.Where(u =>
                db.ShiftSignups.Any(signup =>
                    signup.UserId == u.Id &&
                    signup.Shift != null &&
                    signup.Shift.Event != null &&
                    signup.Shift.Event.CoordinatorId == coordinatorId));
        }

        var user = await query.FirstOrDefaultAsync();

        if (user is null) return null;

        var profile = user.VolunteerProfile;

        var skills = profile is null
            ? new List<VolunteerSkillDto>()
            : await (from vs in db.VolunteerSkills
                     join s in db.Skills on vs.SkillId equals s.Id
                     where vs.VolunteerProfileId == profile.Id
                     select new VolunteerSkillDto(s.Id, s.Name))
                    .ToListAsync();

        return new VolunteerDetailDto(
            user.Id, user.FullName, user.Email, user.PhoneNumber,
            user.PhotoUrl, user.IsActive, user.CreatedAt,
            profile?.City, profile?.DateOfBirth, profile?.Bio,
            profile?.TotalHours ?? 0, skills);
    }
}