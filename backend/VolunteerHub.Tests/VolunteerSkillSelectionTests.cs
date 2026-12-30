using FluentValidation;
using VolunteerHub.Core.DTOs.Skills;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Mapping;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Storage;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.Tests;

/// <summary>
/// Service-level tests using fakes. No database or external image storage is used.
/// The fake profile repository applies the production reconciliation helper so
/// replacement semantics are covered without a relational database.
/// </summary>
public sealed class VolunteerSkillSelectionTests
{
    private const int CallerId = 42;

    [Fact]
    public async Task ReplaceSkillsAsync_SelectsOneSkill()
    {
        var profile = CreateProfile();
        var firstAid = new Skill { Id = 1, Name = "First Aid" };
        var (service, repository, _, _) = CreateService(profile, firstAid);

        var result = await service.ReplaceSkillsAsync(
            CallerId,
            new SelectVolunteerSkillsRequestDto([1]));

        Assert.Single(repository.Calls);
        Assert.Equal([1], SelectedIds(profile));
        Assert.Equal([new SkillResponseDto(1, "First Aid")], result.Skills);
        Assert.Equal("/images/profile.png", result.PhotoUrl);
    }

    [Fact]
    public async Task ReplaceSkillsAsync_SelectsMultipleSkills()
    {
        var profile = CreateProfile();
        var (service, _, _, _) = CreateService(
            profile,
            new Skill { Id = 1, Name = "First Aid" },
            new Skill { Id = 3, Name = "Driving" },
            new Skill { Id = 5, Name = "Cooking" });

        var result = await service.ReplaceSkillsAsync(
            CallerId,
            new SelectVolunteerSkillsRequestDto([1, 3, 5]));

        Assert.Equal([1, 3, 5], SelectedIds(profile));
        Assert.Equal(
            [(5, "Cooking"), (3, "Driving"), (1, "First Aid")],
            result.Skills.Select(skill => (skill.Id, skill.Name)).ToList());
    }

    [Fact]
    public async Task ReplaceSkillsAsync_ReplacesPreviousSelectionAndPreservesUnchangedJoin()
    {
        var profile = CreateProfile();
        var firstAid = new Skill { Id = 1, Name = "First Aid" };
        var driving = new Skill { Id = 2, Name = "Driving" };
        var cooking = new Skill { Id = 3, Name = "Cooking" };

        var preservedJoin = new VolunteerSkill
        {
            VolunteerProfileId = profile.Id,
            SkillId = driving.Id,
            Skill = driving
        };
        profile.VolunteerSkills.Add(new VolunteerSkill
        {
            VolunteerProfileId = profile.Id,
            SkillId = firstAid.Id,
            Skill = firstAid
        });
        profile.VolunteerSkills.Add(preservedJoin);

        var (service, repository, skillRepository, _) =
            CreateService(profile, firstAid, driving, cooking);

        await service.ReplaceSkillsAsync(
            CallerId,
            new SelectVolunteerSkillsRequestDto([2, 3]));

        Assert.Equal([2, 3], SelectedIds(profile));
        Assert.Same(preservedJoin, profile.VolunteerSkills.Single(join => join.SkillId == 2));
        Assert.DoesNotContain(repository.Added, join => join.SkillId == 2);

        var removed = Assert.Single(repository.Removed);
        Assert.Equal(1, removed.SkillId);
        Assert.DoesNotContain(profile.VolunteerSkills, join => join.SkillId == 1);

        Assert.Equal(3, skillRepository.Skills.Count);
        Assert.IsType<VolunteerSkill>(removed);
    }

    [Fact]
    public async Task ReplaceSkillsAsync_EmptyCollectionClearsSelection()
    {
        var profile = CreateProfile();
        var skill = new Skill { Id = 1, Name = "First Aid" };
        profile.VolunteerSkills.Add(new VolunteerSkill
        {
            VolunteerProfileId = profile.Id,
            SkillId = skill.Id,
            Skill = skill
        });

        var (service, repository, skillRepository, _) = CreateService(profile, skill);

        var result = await service.ReplaceSkillsAsync(
            CallerId,
            new SelectVolunteerSkillsRequestDto([]));

        Assert.Empty(profile.VolunteerSkills);
        Assert.Equal([], result.Skills);
        Assert.Single(repository.Removed);
        Assert.Single(skillRepository.Skills);
    }

    [Fact]
    public async Task ReplaceSkillsAsync_RepeatedSelectionDoesNotCreateDuplicateRows()
    {
        var profile = CreateProfile();
        var (service, repository, _, _) = CreateService(
            profile,
            new Skill { Id = 1, Name = "First Aid" },
            new Skill { Id = 2, Name = "Driving" });

        await service.ReplaceSkillsAsync(CallerId, new SelectVolunteerSkillsRequestDto([1, 2]));
        await service.ReplaceSkillsAsync(CallerId, new SelectVolunteerSkillsRequestDto([1, 2]));

        Assert.Equal(2, profile.VolunteerSkills.Count);
        Assert.Equal([1, 2], SelectedIds(profile));
        Assert.Equal(2, repository.Calls.Count);
        Assert.Empty(repository.Removed);
        Assert.Equal(2, repository.Added.Count);
        Assert.Equal(2, repository.Added.Select(join => join.SkillId).Distinct().Count());
    }

    [Fact]
    public async Task ReplaceSkillsAsync_NullCollectionIsRejectedWithoutChanges()
    {
        var profile = CreateProfile();
        var (service, repository, _, _) = CreateService(
            profile,
            new Skill { Id = 1, Name = "First Aid" });

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.ReplaceSkillsAsync(
                CallerId,
                new SelectVolunteerSkillsRequestDto(null)));

        Assert.Empty(repository.Calls);
        Assert.Empty(profile.VolunteerSkills);
    }

    [Fact]
    public async Task ReplaceSkillsAsync_DuplicateIdsAreRejectedWithoutChanges()
    {
        var profile = CreateProfile();
        var (service, repository, _, _) = CreateService(
            profile,
            new Skill { Id = 1, Name = "First Aid" });

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.ReplaceSkillsAsync(
                CallerId,
                new SelectVolunteerSkillsRequestDto([1, 1])));

        Assert.Empty(repository.Calls);
        Assert.Empty(profile.VolunteerSkills);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ReplaceSkillsAsync_NonPositiveIdsAreRejectedWithoutChanges(int invalidId)
    {
        var profile = CreateProfile();
        var (service, repository, _, _) = CreateService(
            profile,
            new Skill { Id = 1, Name = "First Aid" });

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.ReplaceSkillsAsync(
                CallerId,
                new SelectVolunteerSkillsRequestDto([1, invalidId])));

        Assert.Empty(repository.Calls);
        Assert.Empty(profile.VolunteerSkills);
    }

    [Fact]
    public async Task ReplaceSkillsAsync_NonexistentSkillIsRejectedWithoutChanges()
    {
        var profile = CreateProfile();
        var (service, repository, _, _) = CreateService(
            profile,
            new Skill { Id = 1, Name = "First Aid" });

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.ReplaceSkillsAsync(
                CallerId,
                new SelectVolunteerSkillsRequestDto([999])));

        Assert.Empty(repository.Calls);
        Assert.Empty(profile.VolunteerSkills);
    }

    [Fact]
    public async Task ReplaceSkillsAsync_MixedValidAndMissingSkillsRejectsEntireRequest()
    {
        var profile = CreateProfile();
        var skill = new Skill { Id = 1, Name = "First Aid" };
        profile.VolunteerSkills.Add(new VolunteerSkill
        {
            VolunteerProfileId = profile.Id,
            SkillId = skill.Id,
            Skill = skill
        });

        var (service, repository, _, _) = CreateService(profile, skill);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.ReplaceSkillsAsync(
                CallerId,
                new SelectVolunteerSkillsRequestDto([1, 404])));

        Assert.Empty(repository.Calls);
        Assert.Equal([1], SelectedIds(profile));
    }

    [Fact]
    public void ProfileMapping_ReturnsExactlySelectedSkillsAndPreservesExistingFields()
    {
        var profile = CreateProfile(city: "Amman", bio: "Community work");
        var selected = new Skill { Id = 3, Name = "Driving" };
        var unselected = new Skill { Id = 9, Name = "Cooking" };

        profile.VolunteerSkills.Add(new VolunteerSkill
        {
            VolunteerProfileId = profile.Id,
            SkillId = selected.Id,
            Skill = selected
        });
        profile.VolunteerSkills.Add(new VolunteerSkill
        {
            VolunteerProfileId = profile.Id,
            SkillId = selected.Id,
            Skill = selected
        });

        var dto = profile.ToDto();

        Assert.Equal("Amman", dto.City);
        Assert.Equal(new DateTime(2000, 1, 1), dto.DateOfBirth);
        Assert.Equal("Community work", dto.Bio);
        Assert.Equal("/images/profile.png", dto.PhotoUrl);
        Assert.Equal([new SkillResponseDto(3, "Driving")], dto.Skills);
        Assert.DoesNotContain(dto.Skills, skill => skill.Id == unselected.Id);
    }

    [Fact]
    public void ProfileMapping_WithNoSelectionsReturnsEmptySkillCollection()
    {
        var dto = CreateProfile().ToDto();

        Assert.Empty(dto.Skills);
    }

    private static VolunteerProfile CreateProfile(
        string city = "Amman",
        string bio = "Short bio") =>
        new()
        {
            Id = 7,
            UserId = CallerId,
            User = new User
            {
                Id = CallerId,
                FullName = "Test Volunteer",
                Email = "volunteer@example.test",
                PasswordHash = "not-used",
                PhotoUrl = "/images/profile.png"
            },
            City = city,
            DateOfBirth = new DateTime(2000, 1, 1),
            Bio = bio,
            TotalHours = 12
        };

    private static (
        VolunteerProfileService Service,
        FakeProfileRepository Profiles,
        FakeSkillRepository Skills,
        VolunteerProfile Profile) CreateService(
            VolunteerProfile profile,
            params Skill[] skills)
    {
        var profiles = new FakeProfileRepository(profile);
        var skillRepository = new FakeSkillRepository(skills);

        var service = new VolunteerProfileService(
            profiles,
            skillRepository,
            new StubUserRepository(profile.User!),
            new StubImageServices(),
            new UpdateVolunteerProfileDtoValidator(),
            new ProfilePhotoUploadDtoValidator(),
            new SelectVolunteerSkillsRequestDtoValidator());

        return (service, profiles, skillRepository, profile);
    }

    private static List<int> SelectedIds(VolunteerProfile profile) =>
        profile.VolunteerSkills.Select(join => join.SkillId).OrderBy(id => id).ToList();

    private sealed class FakeProfileRepository(VolunteerProfile profile) : IVolunteerProfileRepository
    {
        public List<IReadOnlyCollection<Skill>> Calls { get; } = [];
        public List<VolunteerSkill> Removed { get; } = [];
        public List<VolunteerSkill> Added { get; } = [];

        public Task<VolunteerProfile?> GetByUserIdAsync(int userId) =>
            Task.FromResult(profile.UserId == userId ? profile : null);

        public Task<VolunteerProfile> CreateAsync(VolunteerProfile newProfile) =>
            throw new NotSupportedException("This test uses an existing profile.");

        public Task UpdateAsync(VolunteerProfile updated) =>
            Task.CompletedTask;

        public Task ReplaceSkillsAsync(VolunteerProfile target, IReadOnlyCollection<Skill> skills)
        {
            Calls.Add(skills);

            var (toRemove, toAdd) = VolunteerSkillReconciler.Calculate(target, skills);

            foreach (var join in toRemove)
            {
                Removed.Add(join);
                target.VolunteerSkills.Remove(join);
            }

            foreach (var join in toAdd)
            {
                Added.Add(join);
                target.VolunteerSkills.Add(join);
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ShiftSignup>> GetAttendedSignupsByUserIdAsync(int userId) =>
            Task.FromResult<IReadOnlyList<ShiftSignup>>([]);
    }

    private sealed class FakeSkillRepository(params Skill[] skills) : ISkillRepository
    {
        public List<Skill> Skills { get; } = skills.ToList();

        public Task<IReadOnlyList<Skill>> GetAllAsync() =>
            Task.FromResult<IReadOnlyList<Skill>>(Skills);

        public Task<Skill?> GetByIdAsync(int id) =>
            Task.FromResult(Skills.FirstOrDefault(skill => skill.Id == id));

        public Task<IReadOnlyList<Skill>> GetByIdsAsync(IReadOnlyCollection<int> ids) =>
            Task.FromResult<IReadOnlyList<Skill>>(
                Skills.Where(skill => ids.Contains(skill.Id)).ToList());

        public Task<bool> NameExistsAsync(string name, int? excludedId = null) =>
            Task.FromResult(false);

        public Task<Skill> CreateAsync(Skill skill) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Skill skill) =>
            throw new NotSupportedException();

        public Task DeleteAsync(Skill skill) =>
            throw new NotSupportedException();
    }

    private sealed class StubUserRepository(User user) : IUserRepositry
    {
        public Task<User?> GetByEmailAsync(string email) => Task.FromResult<User?>(null);

        public Task<bool> TryUseVerificationAttemptAsync(int userId, int limit) => throw new NotSupportedException();

        public Task AddAsync(User user) => throw new NotSupportedException();

        public Task<User?> GetByIdAsync(int id) =>
            Task.FromResult(user.Id == id ? user : null);

        public Task UpdateAsync(User user) => Task.CompletedTask;

        public Task<(List<User> Users, int TotalCount)> GetPagedUsersAsync(
            string? search,
            string? roleName,
            bool? isActive,
            int page,
            int pageSize) =>
            throw new NotSupportedException();
    }

    private sealed class StubImageServices : IImageServices
    {
        public Task<string> SaveImageAsync(Stream content, string fileName, long length) =>
            throw new NotSupportedException();

        public void DeleteImage(string imageUrl) =>
            throw new NotSupportedException();
    }
}