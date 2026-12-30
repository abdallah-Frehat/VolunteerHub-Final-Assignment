using VolunteerHub.Core.Entities;

namespace VolunteerHub.Core.Repositry
{
    public interface IEventRepository
    {
        Task<Event?> GetByIdAsync(int id);
        Task<(List<Event> Items, int Total)> GetVisibleEventsAsync(
            int? userId,
            string? role,
            int page,
            int pageSize,
            string? search = null,
            string? city = null,
            int? skillId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sortBy = null,
            string? sortDir = null,
            string? status = null,
            bool? mine = null);
        Task<List<Skill>> GetSkillsByIdsAsync(IEnumerable<int> skillIds);
        Task AddAsync(Event @event);
        Task<bool> HasAnySignupsAsync(int eventId);
        Task DeleteAsync(Event @event);
        Task SaveChangesAsync();
        Task<IReadOnlyCollection<int>> CancelOpenSignupsForEventAsync(int eventId, DateTime decisionAt);
    }
}