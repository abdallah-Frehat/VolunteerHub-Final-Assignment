namespace VolunteerHub.Core.Entities;


// Calculates the minimal VolunteerSkill changes needed to make a profile's
// selected skills match the requested set. It never touches Skill entities.

public static class VolunteerSkillReconciler
{
    public static (IReadOnlyList<VolunteerSkill> ToRemove, IReadOnlyList<VolunteerSkill> ToAdd) Calculate(
        VolunteerProfile profile,
        IReadOnlyCollection<Skill> skills)
    {
        var desiredSkillIds = skills.Select(s => s.Id).Distinct().ToHashSet();
        var existingBySkillId = profile.VolunteerSkills.ToDictionary(vs => vs.SkillId);

        var toRemove = profile.VolunteerSkills
            .Where(vs => !desiredSkillIds.Contains(vs.SkillId))
            .ToList();

        var toAdd = skills
            .Where(s => !existingBySkillId.ContainsKey(s.Id))
            .DistinctBy(s => s.Id)
            .Select(s => new VolunteerSkill
            {
                VolunteerProfileId = profile.Id,
                VolunteerProfile = profile,
                SkillId = s.Id,
                Skill = s
            })
            .ToList();

        return (toRemove, toAdd);
    }
}
