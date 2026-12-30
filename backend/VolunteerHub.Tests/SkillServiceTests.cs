using FluentValidation;
using VolunteerHub.Core.DTOs.Skills;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.Tests;

public sealed class SkillServiceTests
{
    [Fact]
    public async Task CreateAsync_TrimsNameAndPersistsSkill()
    {
        var repository = new FakeSkillRepository();
        var service = CreateService(repository);

        var result = await service.CreateAsync(new CreateSkillRequestDto("  First Aid  "));

        Assert.Equal("First Aid", result.Name);
        var created = Assert.Single(repository.Added);
        Assert.Equal("First Aid", created.Name);
        Assert.Contains(repository.Skills, skill => skill.Name == "First Aid");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_RejectsMissingOrWhitespaceName(string? name)
    {
        var repository = new FakeSkillRepository();
        var service = CreateService(repository);

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.CreateAsync(new CreateSkillRequestDto(name!)));

        Assert.Empty(repository.Added);
    }

    [Fact]
    public async Task CreateAsync_RejectsNameLongerThanEntityLimit()
    {
        var repository = new FakeSkillRepository();
        var service = CreateService(repository);

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.CreateAsync(new CreateSkillRequestDto(new string('a', 101))));

        Assert.Empty(repository.Added);
    }

    [Fact]
    public async Task CreateAsync_RejectsDuplicateName()
    {
        var repository = new FakeSkillRepository(new Skill { Id = 1, Name = "Driving" });
        var service = CreateService(repository);

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.CreateAsync(new CreateSkillRequestDto("Driving")));

        Assert.Empty(repository.Added);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsDtos()
    {
        var repository = new FakeSkillRepository(
            new Skill { Id = 2, Name = "Teaching" },
            new Skill { Id = 1, Name = "Driving" });
        var service = CreateService(repository);

        var result = await service.GetAllAsync();

        Assert.Equal(
            [(1, "Driving"), (2, "Teaching")],
            result.Select(skill => (skill.Id, skill.Name)).ToList());
        Assert.All(result, skill => Assert.IsType<SkillResponseDto>(skill));
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsRequestedSkill()
    {
        var repository = new FakeSkillRepository(new Skill { Id = 7, Name = "Cooking" });
        var service = CreateService(repository);

        var result = await service.GetByIdAsync(7);

        Assert.Equal(new SkillResponseDto(7, "Cooking"), result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetByIdAsync_RejectsInvalidId(int id)
    {
        var service = CreateService(new FakeSkillRepository());

        await Assert.ThrowsAsync<BadRequestException>(() => service.GetByIdAsync(id));
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNotFoundForMissingSkill()
    {
        var service = CreateService(new FakeSkillRepository());

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(999));
    }

    [Fact]
    public async Task UpdateAsync_TrimsAndPersistsNewName()
    {
        var skill = new Skill { Id = 5, Name = "Old name" };
        var repository = new FakeSkillRepository(skill);
        var service = CreateService(repository);

        var result = await service.UpdateAsync(5, new UpdateSkillRequestDto("  New name  "));

        Assert.Equal(new SkillResponseDto(5, "New name"), result);
        Assert.Equal("New name", skill.Name);
        Assert.Same(skill, Assert.Single(repository.Updated));
    }

    [Fact]
    public async Task UpdateAsync_RejectsInvalidName()
    {
        var skill = new Skill { Id = 5, Name = "Old name" };
        var repository = new FakeSkillRepository(skill);
        var service = CreateService(repository);

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.UpdateAsync(5, new UpdateSkillRequestDto("   ")));

        Assert.Equal("Old name", skill.Name);
        Assert.Empty(repository.Updated);
    }

    [Fact]
    public async Task UpdateAsync_ReturnsNotFoundForMissingSkill()
    {
        var service = CreateService(new FakeSkillRepository());

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.UpdateAsync(999, new UpdateSkillRequestDto("New name")));
    }

    [Fact]
    public async Task UpdateAsync_RejectsDuplicateName()
    {
        var repository = new FakeSkillRepository(
            new Skill { Id = 1, Name = "Old name" },
            new Skill { Id = 2, Name = "Taken" });
        var service = CreateService(repository);

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.UpdateAsync(1, new UpdateSkillRequestDto("Taken")));

        Assert.Equal("Old name", repository.Skills.Single(s => s.Id == 1).Name);
    }

    [Fact]
    public async Task DeleteAsync_RemovesOnlyTheRequestedSkill()
    {
        var skill = new Skill { Id = 8, Name = "Logistics" };
        var repository = new FakeSkillRepository(
            skill,
            new Skill { Id = 9, Name = "Fundraising" });
        var service = CreateService(repository);

        await service.DeleteAsync(8);

        Assert.Same(skill, Assert.Single(repository.Deleted));
        Assert.DoesNotContain(repository.Skills, item => item.Id == 8);
        Assert.Contains(repository.Skills, item => item.Id == 9);
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(8));
    }

    [Fact]
    public async Task DeleteAsync_ReturnsNotFoundForMissingSkill()
    {
        var service = CreateService(new FakeSkillRepository());

        await Assert.ThrowsAsync<NotFoundException>(() => service.DeleteAsync(999));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task DeleteAsync_RejectsInvalidId(int id)
    {
        var service = CreateService(new FakeSkillRepository());

        await Assert.ThrowsAsync<BadRequestException>(() => service.DeleteAsync(id));
    }

    private static SkillService CreateService(FakeSkillRepository repository) =>
        new(
            repository,
            new CreateSkillRequestDtoValidator(),
            new UpdateSkillRequestDtoValidator());

    private sealed class FakeSkillRepository : ISkillRepository
    {
        private int _nextId = 1;

        public FakeSkillRepository(params Skill[] skills)
        {
            Skills = skills.ToList();
            _nextId = Skills.Count == 0 ? 1 : Skills.Max(s => s.Id) + 1;
        }

        public List<Skill> Skills { get; }
        public List<Skill> Added { get; } = [];
        public List<Skill> Updated { get; } = [];
        public List<Skill> Deleted { get; } = [];

        public Task<IReadOnlyList<Skill>> GetAllAsync() =>
            Task.FromResult<IReadOnlyList<Skill>>(Skills.OrderBy(s => s.Id).ToList());

        public Task<Skill?> GetByIdAsync(int id) =>
            Task.FromResult(Skills.FirstOrDefault(skill => skill.Id == id));

        public Task<IReadOnlyList<Skill>> GetByIdsAsync(IReadOnlyCollection<int> ids) =>
            Task.FromResult<IReadOnlyList<Skill>>(
                Skills.Where(skill => ids.Contains(skill.Id)).ToList());

        public Task<bool> NameExistsAsync(string name, int? excludedId = null) =>
            Task.FromResult(Skills.Any(skill =>
                skill.Name == name && (!excludedId.HasValue || skill.Id != excludedId.Value)));

        public Task<Skill> CreateAsync(Skill skill)
        {
            skill.Id = _nextId++;
            Skills.Add(skill);
            Added.Add(skill);
            return Task.FromResult(skill);
        }

        public Task UpdateAsync(Skill skill)
        {
            Updated.Add(skill);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Skill skill)
        {
            Skills.RemoveAll(item => item.Id == skill.Id);
            Deleted.Add(skill);
            return Task.CompletedTask;
        }
    }
}
