namespace VolunteerHub.Core.DTOs;

public record PageResult<T>(List<T> Items, int Page, int PageSize, int Total);