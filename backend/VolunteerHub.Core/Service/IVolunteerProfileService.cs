using VolunteerHub.Core.DTOs.VolunteerProfiles;

namespace VolunteerHub.Core.Service;

public interface IVolunteerProfileService
{
    Task<VolunteerProfileResponseDto> GetMyProfileAsync(int userId);
    Task<VolunteerProfileResponseDto> UpdateMyProfileAsync(int userId, UpdateVolunteerProfileDto dto);
    Task<VolunteerProfileResponseDto> ReplaceSkillsAsync(
        int userId,
        SelectVolunteerSkillsRequestDto dto);

  
    //Stores the authenticated caller's profile photo and returns its public URL.
 
    Task<ProfilePhotoResponseDto> UploadMyPhotoAsync(
        int userId,
        Stream content,
        ProfilePhotoUploadDto photo);


    Task<VolunteerHoursHistoryResponseDto> GetMyHoursAndHistoryAsync(int userId);
}
