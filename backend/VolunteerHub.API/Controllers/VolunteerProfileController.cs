using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[Route("api/volunteers/me/profile")]
[ApiController]
[Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
public class VolunteerProfileController(
    IVolunteerProfileService profileService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<VolunteerProfileResponseDto>> GetMyProfile()
        => Ok(await profileService.GetMyProfileAsync(currentUser.UserId));

    [HttpPut]
    public async Task<ActionResult<VolunteerProfileResponseDto>> UpdateMyProfile(UpdateVolunteerProfileDto dto)
        => Ok(await profileService.UpdateMyProfileAsync(currentUser.UserId, dto));

    [HttpPut("skills")]
    [Authorize(Policy = AuthorizationPolicies.VolunteerOnly)]
    public async Task<ActionResult<VolunteerProfileResponseDto>> SelectMySkills(
        [FromBody] SelectVolunteerSkillsRequestDto dto)
        => Ok(await profileService.ReplaceSkillsAsync(currentUser.UserId, dto));



    [HttpGet("/api/volunteers/me/history")]
    [Authorize(Policy = AuthorizationPolicies.VolunteerOnly)]
    public async Task<ActionResult<VolunteerHoursHistoryResponseDto>> GetMyHoursAndHistory()
    => Ok(await profileService.GetMyHoursAndHistoryAsync(currentUser.UserId));
}

