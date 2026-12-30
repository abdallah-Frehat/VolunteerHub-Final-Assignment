using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using VolunteerHub.Core.Entities;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Tests;

public sealed class SkillRelationshipTests
{
    [Fact]
    public void SkillName_UsesExistingUniqueIndexAndLengthLimit()
    {
        using var db = CreateContext();

        var skillType = db.Model.FindEntityType(typeof(Skill))!;
        var name = skillType.FindProperty(nameof(Skill.Name))!;

        Assert.False(name.IsNullable);
        Assert.Equal(100, name.GetMaxLength());
        Assert.Contains(
            skillType.GetIndexes(),
            index => index.IsUnique &&
                     index.Properties.Count == 1 &&
                     index.Properties[0].Name == nameof(Skill.Name));
    }

    [Fact]
    public void SkillForeignKeys_CascadeOnlyFromJoinTables()
    {
        using var db = CreateContext();

        Assert.Equal(
            DeleteBehavior.Cascade,
            GetSkillForeignKey<VolunteerSkill>(db).DeleteBehavior);
        Assert.Equal(
            DeleteBehavior.Cascade,
            GetSkillForeignKey<EventSkill>(db).DeleteBehavior);

        Assert.DoesNotContain(
            db.Model.FindEntityType(typeof(VolunteerProfile))!.GetForeignKeys(),
            fk => fk.PrincipalEntityType.ClrType == typeof(Skill));
        Assert.DoesNotContain(
            db.Model.FindEntityType(typeof(Event))!.GetForeignKeys(),
            fk => fk.PrincipalEntityType.ClrType == typeof(Skill));
        Assert.DoesNotContain(
            db.Model.FindEntityType(typeof(User))!.GetForeignKeys(),
            fk => fk.PrincipalEntityType.ClrType == typeof(Skill));
    }

    [Fact]
    public void DeletingSkill_MarksOnlyJoinRowsDeleted()
    {
        using var db = CreateContext();

        var skill = new Skill { Id = 7, Name = "First Aid" };
        var user = new User { Id = 4, FullName = "Owner", Email = "owner@example.test" };
        var profile = new VolunteerProfile { Id = 3, UserId = user.Id };
        var @event = new Event { Id = 9, Title = "Charity event", CoordinatorId = user.Id };
        var volunteerSkill = new VolunteerSkill { VolunteerProfileId = profile.Id, SkillId = skill.Id };
        var eventSkill = new EventSkill { EventId = @event.Id, SkillId = skill.Id };

        db.AttachRange(user, profile, skill, @event, volunteerSkill, eventSkill);

        db.Skills.Remove(skill);

        var deletedTypes = db.ChangeTracker.Entries()
            .Where(entry => entry.State == EntityState.Deleted)
            .Select(entry => entry.Entity.GetType())
            .ToList();

        Assert.Contains(typeof(Skill), deletedTypes);
        Assert.Contains(typeof(VolunteerSkill), deletedTypes);
        Assert.Contains(typeof(EventSkill), deletedTypes);

        Assert.DoesNotContain(typeof(VolunteerProfile), deletedTypes);
        Assert.DoesNotContain(typeof(User), deletedTypes);
        Assert.DoesNotContain(typeof(Event), deletedTypes);
    }

    private static IForeignKey GetSkillForeignKey<TDependent>(AppDbContext db)
        where TDependent : class =>
        Assert.Single(
            db.Model.FindEntityType(typeof(TDependent))!.GetForeignKeys(),
            fk => fk.PrincipalEntityType.ClrType == typeof(Skill));

    private static AppDbContext CreateContext()
    {
        // Used only to build the EF model and inspect tracked state; no
        // connection is opened and no production connection string is used.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=model-inspection-only;Username=none;Password=none")
            .Options;

        return new AppDbContext(options);
    }
}
