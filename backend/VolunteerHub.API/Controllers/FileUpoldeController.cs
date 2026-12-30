using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class FileUpoldeController(
        IVolunteerProfileService profileService,
        ICurrentUser currentUser) : ControllerBase
    {
        [HttpPost("upload-image")]
        [Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
        public async Task<ActionResult<ProfilePhotoResponseDto>> UploadImage(IFormFile file)
        {
            if (file is null || file.Length == 0)
            {
                throw new BadRequestException("A photo file is required.");
            }

            await using var stream = file.OpenReadStream();

            var result = await profileService.UploadMyPhotoAsync(
                currentUser.UserId,
                stream,
                new ProfilePhotoUploadDto(file.FileName, file.Length));

            return Ok(result);
        }
    }
}
