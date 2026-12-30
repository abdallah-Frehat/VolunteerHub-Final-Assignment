using Microsoft.EntityFrameworkCore;
using Npgsql;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository;

public class VolunteerProfileRepository(AppDbContext db) : IVolunteerProfileRepository
{
    public async Task<VolunteerProfile?> GetByUserIdAsync(int userId)
    {
        return await db.VolunteerProfiles
            .Include(p => p.User)
            .Include(p => p.VolunteerSkills)
                .ThenInclude(vs => vs.Skill)
            .FirstOrDefaultAsync(p => p.UserId == userId);
    }

    public async Task<VolunteerProfile> CreateAsync(VolunteerProfile profile)
    {
        try
        {
            db.VolunteerProfiles.Add(profile);
            await db.SaveChangesAsync();
            return profile;
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("This volunteer already has a profile.");
        }
    }

    public async Task UpdateAsync(VolunteerProfile profile)
    {
        db.VolunteerProfiles.Update(profile);
        await db.SaveChangesAsync();
    }

    public async Task ReplaceSkillsAsync(VolunteerProfile profile, IReadOnlyCollection<Skill> skills)
    {
        var (toRemove, toAdd) = VolunteerSkillReconciler.Calculate(profile, skills);

        foreach (var join in toRemove)
        {
            db.VolunteerSkills.Remove(join);
            profile.VolunteerSkills.Remove(join);
        }

        foreach (var join in toAdd)
        {
            db.VolunteerSkills.Add(join);
            profile.VolunteerSkills.Add(join);
        }

        // All relationship changes are saved in one unit of work; Skill rows
        // are never removed here.
        await db.SaveChangesAsync();
        

    }
    public async Task<IReadOnlyList<ShiftSignup>> GetAttendedSignupsByUserIdAsync(int userId)
    {
        return await db.ShiftSignups
            .AsNoTracking()
            .Include(ss => ss.Shift)
                .ThenInclude(s => s!.Event)
            .Where(ss => ss.UserId == userId && ss.Status == "Attended")
            .OrderByDescending(ss => ss.CheckInTime ?? ss.Shift!.StartTime)
            .ToListAsync();
    }
}