using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolunteerHub.API.Authorization;
using VolunteerHub.Core.DTOs.Skills;
using VolunteerHub.Core.Service;

namespace VolunteerHub.API.Controllers;

[ApiController]
[Route("api/skills")]
public class SkillsController(ISkillService skillService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
    public async Task<ActionResult<IReadOnlyList<SkillResponseDto>>> GetAll()
        => Ok(await skillService.GetAllAsync());

    [HttpGet("{id:int}")]
    [Authorize(Policy = AuthorizationPolicies.AuthenticatedUser)]
    public async Task<ActionResult<SkillResponseDto>> GetById(int id)
        => Ok(await skillService.GetByIdAsync(id));

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<ActionResult<SkillResponseDto>> Create([FromBody] CreateSkillRequestDto dto)
        => Ok(await skillService.CreateAsync(dto));

    [HttpPut("{id:int}")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<ActionResult<SkillResponseDto>> Update(
        int id,
        [FromBody] UpdateSkillRequestDto dto)
        => Ok(await skillService.UpdateAsync(id, dto));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    public async Task<IActionResult> Delete(int id)
    {
        await skillService.DeleteAsync(id);
        return NoContent();
    }
}
