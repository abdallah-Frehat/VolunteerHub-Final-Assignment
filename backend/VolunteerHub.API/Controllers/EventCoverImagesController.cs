using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.VolunteerProfiles;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Storage;

namespace VolunteerHub.API.Controllers;

/// <summary>
/// Stores an event cover picture and returns its URL. The URL becomes part of an event only
/// when it is sent as CoverImageUrl, where the event's own validation and ownership rules apply.
/// </summary>
[ApiController]
[Route("api/events/cover-image")]
[Authorize(Policy = AuthorizationPolicies.EventStaff)]
public class EventCoverImagesController(
    IImageServices imageServices,
    IValidator<ProfilePhotoUploadDto> imageValidator) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<EventCoverImageResponseDto>> Upload(IFormFile file)
    {
        if (file is null || file.Length == 0)
        {
            throw new BadRequestException("An image file is required.");
        }

        // Same formats and size limit as profile photos.
        await imageValidator.ValidateAndThrowAsync(new ProfilePhotoUploadDto(file.FileName, file.Length));

        await using var stream = file.OpenReadStream();
        var imageUrl = await imageServices.SaveImageAsync(stream, file.FileName, file.Length);

        return Ok(new EventCoverImageResponseDto(imageUrl));
    }
}
