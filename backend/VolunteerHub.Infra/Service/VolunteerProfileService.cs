using FluentValidation;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Mapping;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Service;
using VolunteerHub.Core.Storage;

namespace VolunteerHub.Infra.Service;

public class VolunteerProfileService(
    IVolunteerProfileRepository repository,
    ISkillRepository skillRepository,
    IUserRepositry userRepository,
    IImageServices imageServices,
    IValidator<UpdateVolunteerProfileDto> validator,
    IValidator<ProfilePhotoUploadDto> photoValidator,
    IValidator<SelectVolunteerSkillsRequestDto> selectionValidator) : IVolunteerProfileService
{
    public async Task<VolunteerProfileResponseDto> GetMyProfileAsync(int userId)
    {
        var profile = await GetOrCreateAsync(userId);
        return profile.ToDto();
    }

    public async Task<VolunteerProfileResponseDto> UpdateMyProfileAsync(int userId, UpdateVolunteerProfileDto dto)
    {
        await validator.ValidateAndThrowAsync(dto);

        var profile = await GetOrCreateAsync(userId);

        profile.City = dto.City;
        profile.Bio = dto.Bio;
       
        profile.DateOfBirth = dto.DateOfBirth.HasValue
            ? DateTime.SpecifyKind(dto.DateOfBirth.Value.Date, DateTimeKind.Utc)
            : null;

        await repository.UpdateAsync(profile);
        return profile.ToDto();
    }

    public async Task<VolunteerProfileResponseDto> ReplaceSkillsAsync(
        int userId,
        SelectVolunteerSkillsRequestDto dto)
    {
        await selectionValidator.ValidateAndThrowAsync(dto);

        var requestedIds = dto.SkillIds!;
        var skills = await skillRepository.GetByIdsAsync(requestedIds);

        var foundIds = skills.Select(s => s.Id).ToHashSet();
        var missingIds = requestedIds.Where(id => !foundIds.Contains(id)).Distinct().ToList();
        if (missingIds.Count > 0)
        {
            throw new NotFoundException(
                $"Skill(s) not found: {string.Join(", ", missingIds)}.");
        }

        var profile = await GetOrCreateAsync(userId);
        await repository.ReplaceSkillsAsync(profile, skills);

        return profile.ToDto();
    }

    public async Task<ProfilePhotoResponseDto> UploadMyPhotoAsync(
        int userId,
        Stream content,
        ProfilePhotoUploadDto photo)
    {
        await photoValidator.ValidateAndThrowAsync(photo);

        // Check the caller before writing any bytes so a bad id cannot leave an orphan.
        var user = await userRepository.GetByIdAsync(userId)
            ?? throw new NotFoundException($"User {userId} was not found.");

        var photoUrl = await imageServices.SaveImageAsync(content, photo.FileName, photo.Length);

        var previousPhotoUrl = user.PhotoUrl;

        try
        {
            user.PhotoUrl = photoUrl;
            await userRepository.UpdateAsync(user);
        }
        catch
        {
            user.PhotoUrl = previousPhotoUrl;

            // The new photo is only deleted when persistence failed; the old
            // PhotoUrl remains untouched until the update succeeds.
            imageServices.DeleteImage(photoUrl);
            throw;
        }

        return new ProfilePhotoResponseDto(photoUrl);
    }

    private async Task<VolunteerProfile> GetOrCreateAsync(int userId)
    {
        var profile = await repository.GetByUserIdAsync(userId);
        if (profile is not null) return profile;

        var created = await repository.CreateAsync(new VolunteerProfile { UserId = userId });
        created.User ??= await userRepository.GetByIdAsync(userId);
        return created;
    }

    public async Task<VolunteerHoursHistoryResponseDto> GetMyHoursAndHistoryAsync(int userId)
    {
        var profile = await GetOrCreateAsync(userId);
        var attendedSignups = await repository.GetAttendedSignupsByUserIdAsync(userId);

        var items = attendedSignups.Select(ss => new AttendedShiftHistoryItemDto(
            ss.Id,
            ss.ShiftId,
            ss.Shift?.Title ?? string.Empty,
            ss.Shift?.EventId ?? 0,
            ss.Shift?.Event?.Title ?? string.Empty,
            ss.Shift?.StartTime ?? DateTime.MinValue,
            ss.Shift?.EndTime ?? DateTime.MinValue,
            ss.CheckInTime,
            ss.HoursCredited,
            ss.Status)).ToList();

        // Use profile.TotalHours so it reflects live check-ins as well as seeded/credited hours,
        // falling back to summed HoursCredited if needed.
        var totalHours = profile.TotalHours > 0 || items.Count == 0
            ? profile.TotalHours
            : items.Sum(i => i.HoursCredited);

        return new VolunteerHoursHistoryResponseDto(
            TotalCreditedHours: totalHours,
            AttendedShiftsCount: items.Count,
            AttendedShifts: items);
    }
}