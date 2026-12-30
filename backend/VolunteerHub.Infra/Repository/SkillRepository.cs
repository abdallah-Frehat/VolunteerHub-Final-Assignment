using Microsoft.EntityFrameworkCore;
using Npgsql;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repository;

public class SkillRepository(AppDbContext db) : ISkillRepository
{
    public async Task<IReadOnlyList<Skill>> GetAllAsync() =>
        await db.Skills
            .OrderBy(s => s.Name)
            .ToListAsync();

    public async Task<Skill?> GetByIdAsync(int id) =>
        await db.Skills.FirstOrDefaultAsync(s => s.Id == id);

    public async Task<IReadOnlyList<Skill>> GetByIdsAsync(IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await db.Skills
            .Where(s => ids.Contains(s.Id))
            .ToListAsync();
    }

    public async Task<bool> NameExistsAsync(string name, int? excludedId = null) =>
        await db.Skills.AnyAsync(s =>
            s.Name == name && (!excludedId.HasValue || s.Id != excludedId.Value));

    public async Task<Skill> CreateAsync(Skill skill)
    {
        try
        {
            db.Skills.Add(skill);
            await db.SaveChangesAsync();
            return skill;
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("A skill with this name already exists.");
        }
    }

    public async Task UpdateAsync(Skill skill)
    {
        try
        {
            db.Skills.Update(skill);
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("A skill with this name already exists.");
        }
    }

    public async Task DeleteAsync(Skill skill)
    {
        // VolunteerSkill and EventSkill cascade from SkillId, so deleting only
        // the Skill removes just those join rows. Profiles, users and events
        // are not affected. SaveChangesAsync runs this in one transaction.
        db.Skills.Remove(skill);
        await db.SaveChangesAsync();
    }
}
