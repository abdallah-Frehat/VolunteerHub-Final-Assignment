using System.Reflection;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using VolunteerHub.API.Authorization;
using VolunteerHub.API.Controllers;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Storage;
using VolunteerHub.Core.Validators;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.Tests;

public sealed class ProfileAndPhotoTests
{
    private const int CallerId = 42;

    [Fact]
    public async Task UpdateMyProfileAsync_PersistsFieldsForTheGivenUserOnly()
    {
        var user = CreateUser(CallerId, "/images/old.jpg");
        var profile = new VolunteerProfile { Id = 3, UserId = CallerId, User = user };
        var repository = new FakeProfileRepository(profile);
        var service = CreateService(repository, new FakeUserRepository(user));

        var result = await service.UpdateMyProfileAsync(
            CallerId,
            new UpdateVolunteerProfileDto("Amman", new DateTime(1990, 1, 2), "Short bio"));

        Assert.Same(profile, repository.UpdatedProfile);
        Assert.Equal("Amman", profile.City);
        Assert.Equal("Short bio", profile.Bio);
        Assert.Equal(new DateTime(1990, 1, 2, 0, 0, 0, DateTimeKind.Utc), profile.DateOfBirth);
        Assert.Equal(result.City, profile.City);
        Assert.Equal(result.Bio, profile.Bio);
        Assert.Equal("/images/old.jpg", result.PhotoUrl);
    }

    [Fact]
    public async Task GetMyProfileAsync_ReturnsPhotoUrlStoredOnUser()
    {
        var user = CreateUser(CallerId, "/images/saved.jpg");
        var profile = new VolunteerProfile { Id = 3, UserId = CallerId, User = user };
        var service = CreateService(new FakeProfileRepository(profile), new FakeUserRepository(user));

        var result = await service.GetMyProfileAsync(CallerId);

        Assert.Equal("/images/saved.jpg", result.PhotoUrl);
    }

    [Fact]
    public async Task GetMyProfileAsync_ReturnsPhotoUrlWhenProfileIsCreatedOnFirstRead()
    {
        var user = CreateUser(CallerId, "/images/first.jpg");
        var service = CreateService(new FakeProfileRepository(null), new FakeUserRepository(user));

        var result = await service.GetMyProfileAsync(CallerId);

        Assert.Equal("/images/first.jpg", result.PhotoUrl);
    }

    [Fact]
    public async Task Controllers_ReadCallerIdOnlyFromCurrentUser()
    {
        var profileService = new RecordingProfileService();
        var profileController = new VolunteerProfileController(profileService, new FakeCurrentUser(CallerId, Roles.Volunteer));

        await profileController.GetMyProfile();
        await profileController.UpdateMyProfile(new UpdateVolunteerProfileDto(null, null, null));
        await profileController.SelectMySkills(new SelectVolunteerSkillsRequestDto([1]));

        Assert.Equal([CallerId, CallerId, CallerId], profileService.UserIds);

        Assert.DoesNotContain(
            typeof(UpdateVolunteerProfileDto).GetProperties().Select(p => p.Name),
            name => name is "UserId" or "Id");

        Assert.DoesNotContain(
            typeof(SelectVolunteerSkillsRequestDto).GetProperties().Select(p => p.Name),
            name => name is "UserId" or "VolunteerId" or "VolunteerProfileId" or "Id");

        Assert.DoesNotContain(
            typeof(VolunteerProfileController).GetMethod(nameof(VolunteerProfileController.UpdateMyProfile))!.GetParameters(),
            parameter => parameter.ParameterType == typeof(int));
    }

    [Fact]
    public async Task UploadMyPhotoAsync_StoresImageAndPersistsUrlToAuthenticatedUser()
    {
        var user = CreateUser(CallerId, null);
        var users = new FakeUserRepository(user);
        var images = new FakeImageServices();
        var service = CreateService(new FakeProfileRepository(null), users, images);

        var result = await service.UploadMyPhotoAsync(
            CallerId,
            new MemoryStream([1, 2, 3]),
            new ProfilePhotoUploadDto("profile.png", 3));

        Assert.Equal(FakeImageServices.GeneratedUrl, result.PhotoUrl);
        Assert.Equal(FakeImageServices.GeneratedUrl, user.PhotoUrl);
        Assert.Equal(1, images.SaveCount);
        Assert.Equal("profile.png", images.SavedFileName);
    }

    [Theory]
    [InlineData("malware.exe", 10)]
    [InlineData("photo.jpg", (2 * 1024 * 1024) + 1)]
    public async Task UploadMyPhotoAsync_RejectsInvalidFilesBeforeWritingToDisk(string fileName, long length)
    {
        var user = CreateUser(CallerId, null);
        var images = new FakeImageServices();
        var service = CreateService(new FakeProfileRepository(null), new FakeUserRepository(user), images);

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.UploadMyPhotoAsync(
                CallerId,
                new MemoryStream([1]),
                new ProfilePhotoUploadDto(fileName, length)));

        Assert.Equal(0, images.SaveCount);
        Assert.Null(user.PhotoUrl);
    }

    [Fact]
    public async Task UploadMyPhotoAsync_PersistenceFailureDeletesUploadedFileAndKeepsOldPhoto()
    {
        var user = CreateUser(CallerId, "/images/old.jpg");
        var users = new FakeUserRepository(user) { ThrowOnUpdate = true };
        var images = new FakeImageServices();
        var service = CreateService(new FakeProfileRepository(null), users, images);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UploadMyPhotoAsync(
                CallerId,
                new MemoryStream([1, 2, 3]),
                new ProfilePhotoUploadDto("new.jpg", 3)));

        Assert.Equal(FakeImageServices.GeneratedUrl, images.DeletedUrl);
        Assert.Equal("/images/old.jpg", user.PhotoUrl);
    }

    [Fact]
    public async Task UploadImage_WithMissingFile_IsRejected()
    {
        var controller = new FileUpoldeController(
            new RecordingProfileService(),
            new FakeCurrentUser(CallerId, Roles.Volunteer));

        await Assert.ThrowsAsync<BadRequestException>(async () => await controller.UploadImage(null!));
    }

    [Fact]
    public void ProfileAndUploadEndpoints_UseCentralAuthenticatedPolicy()
    {
        var profilePolicy = typeof(VolunteerProfileController)
            .GetCustomAttribute<AuthorizeAttribute>()!;

        var uploadPolicy = typeof(FileUpoldeController)
            .GetMethod(nameof(FileUpoldeController.UploadImage))!
            .GetCustomAttribute<AuthorizeAttribute>()!;

        Assert.Equal(AuthorizationPolicies.AuthenticatedUser, profilePolicy.Policy);
        Assert.Equal(AuthorizationPolicies.AuthenticatedUser, uploadPolicy.Policy);
        Assert.True(string.IsNullOrWhiteSpace(profilePolicy.Roles));
        Assert.True(string.IsNullOrWhiteSpace(uploadPolicy.Roles));
    }

    private static VolunteerProfileService CreateService(
        FakeProfileRepository profiles,
        FakeUserRepository users,
        FakeImageServices? images = null,
        ISkillRepository? skills = null) =>
        new(
            profiles,
            skills ?? new StubSkillRepository(),
            users,
            images ?? new FakeImageServices(),
            new UpdateVolunteerProfileDtoValidator(),
            new ProfilePhotoUploadDtoValidator(),
            new SelectVolunteerSkillsRequestDtoValidator());

    private static User CreateUser(int id, string? photoUrl) => new()
    {
        Id = id,
        FullName = "Test User",
        Email = $"user{id}@example.test",
        PasswordHash = "not-used",
        PhotoUrl = photoUrl,
        RoleId = 1
    };

    private sealed class FakeProfileRepository(VolunteerProfile? profile) : IVolunteerProfileRepository
    {
        public VolunteerProfile? UpdatedProfile { get; private set; }

        public Task<VolunteerProfile?> GetByUserIdAsync(int userId) =>
            Task.FromResult(profile?.UserId == userId ? profile : null);

        public Task<VolunteerProfile> CreateAsync(VolunteerProfile newProfile) =>
            Task.FromResult(newProfile);

        public Task UpdateAsync(VolunteerProfile updated)
        {
            UpdatedProfile = updated;
            return Task.CompletedTask;
        }

        public Task ReplaceSkillsAsync(VolunteerProfile target, IReadOnlyCollection<Skill> skills) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<ShiftSignup>> GetAttendedSignupsByUserIdAsync(int userId) =>
            Task.FromResult<IReadOnlyList<ShiftSignup>>([]);
    }

    private sealed class FakeUserRepository(params User[] users) : IUserRepositry
    {
        private readonly Dictionary<int, User> _users = users.ToDictionary(u => u.Id);

        public bool ThrowOnUpdate { get; init; }

        public Task<User?> GetByEmailAsync(string email) =>
            Task.FromResult(_users.Values.FirstOrDefault(u => u.Email == email));

        public Task<bool> TryUseVerificationAttemptAsync(int userId, int limit) => throw new NotSupportedException();

        public Task AddAsync(User user)
        {
            _users[user.Id] = user;
            return Task.CompletedTask;
        }

        public Task<User?> GetByIdAsync(int id) =>
            Task.FromResult(_users.GetValueOrDefault(id));

        public Task UpdateAsync(User user)
        {
            if (ThrowOnUpdate)
            {
                throw new InvalidOperationException("Simulated database failure.");
            }

            _users[user.Id] = user;
            return Task.CompletedTask;
        }

        public Task<(List<User> Users, int TotalCount)> GetPagedUsersAsync(
            string? search,
            string? roleName,
            bool? isActive,
            int page,
            int pageSize) =>
            throw new NotSupportedException();
    }

    private sealed class StubSkillRepository : ISkillRepository
    {
        public Task<IReadOnlyList<Skill>> GetAllAsync() =>
            Task.FromResult<IReadOnlyList<Skill>>([]);

        public Task<Skill?> GetByIdAsync(int id) =>
            Task.FromResult<Skill?>(null);

        public Task<IReadOnlyList<Skill>> GetByIdsAsync(IReadOnlyCollection<int> ids) =>
            Task.FromResult<IReadOnlyList<Skill>>([]);

        public Task<bool> NameExistsAsync(string name, int? excludedId = null) =>
            Task.FromResult(false);

        public Task<Skill> CreateAsync(Skill skill) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Skill skill) =>
            throw new NotSupportedException();

        public Task DeleteAsync(Skill skill) =>
            throw new NotSupportedException();
    }

    private sealed class FakeImageServices : IImageServices
    {
        public const string GeneratedUrl = "/images/generated-photo.jpg";

        public int SaveCount { get; private set; }
        public string? SavedFileName { get; private set; }
        public string? DeletedUrl { get; private set; }

        public Task<string> SaveImageAsync(Stream content, string fileName, long length)
        {
            SaveCount++;
            SavedFileName = fileName;
            return Task.FromResult(GeneratedUrl);
        }

        public void DeleteImage(string imageUrl) => DeletedUrl = imageUrl;
    }

    private sealed class FakeCurrentUser(int userId, string role) : ICurrentUser
    {
        public int UserId => userId;
        public string Role => role;
    }

    private sealed class RecordingProfileService : IVolunteerProfileService
    {
        public List<int> UserIds { get; } = [];

        public Task<VolunteerProfileResponseDto> GetMyProfileAsync(int userId)
        {
            UserIds.Add(userId);
            return Task.FromResult(new VolunteerProfileResponseDto(1,3, null, null, null, 0, null));
        }

        public Task<VolunteerProfileResponseDto> UpdateMyProfileAsync(int userId, UpdateVolunteerProfileDto dto)
        {
            UserIds.Add(userId);
            return Task.FromResult(new VolunteerProfileResponseDto(1, 3,dto.City, dto.DateOfBirth, dto.Bio, 0, null));
        }

        public Task<VolunteerProfileResponseDto> ReplaceSkillsAsync(
            int userId,
            SelectVolunteerSkillsRequestDto dto)
        {
            UserIds.Add(userId);
            return Task.FromResult(new VolunteerProfileResponseDto(1,3, null, null, null, 0, null));
        }

        public Task<ProfilePhotoResponseDto> UploadMyPhotoAsync(
            int userId,
            Stream content,
            ProfilePhotoUploadDto photo)
        {
            UserIds.Add(userId);
            return Task.FromResult(new ProfilePhotoResponseDto(photo.FileName));
        }

        public Task<VolunteerHoursHistoryResponseDto> GetMyHoursAndHistoryAsync(int userId)
        {
            UserIds.Add(userId);
            return Task.FromResult(new VolunteerHoursHistoryResponseDto(0m, 0, []));
        }
    }
}