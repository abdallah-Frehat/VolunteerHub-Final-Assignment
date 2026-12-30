using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.DTOs
{
    public record UpdateEventRequestDto(
        string Title,
        string Description,
        string Location,
        string City,
        DateTime StartDate,
        DateTime EndDate,
        string? CoverImageUrl = null,
        string? Status = null,
        List<int>? RequiredSkillIds = null,
        string? GroupLink = null);
}