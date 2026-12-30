using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Repositories
{
    public class EventRepository(AppDbContext db) : IEventRepository
    {
        public async Task<Event?> GetByIdAsync(int id)
        {
            return await db.Events
                .Include(e => e.EventSkills)
                    .ThenInclude(es => es.Skill)
                .Include(e => e.Shifts)
                .Include(e => e.Coordinator)
                .FirstOrDefaultAsync(e => e.Id == id);
        }

        public async Task<(List<Event> Items, int Total)> GetVisibleEventsAsync(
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
            bool? mine = null)
        {
            var query = db.Events
                .AsNoTracking()
                .AsQueryable();

            var isAdmin = string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);
            var isCoordinator = string.Equals(role, "Coordinator", StringComparison.OrdinalIgnoreCase);

            if (mine == true)
            {
                // Managed-events view. Identity comes only from the authenticated
                // user context; Admin sees all events, Coordinators only their own.
                if (isCoordinator && userId.HasValue)
                {
                    query = query.Where(e => e.CoordinatorId == userId.Value);
                }
            }
            else if (isAdmin)
            {
            }
            else if (isCoordinator && userId.HasValue)
            {
                query = query.Where(e => e.Status == "Published" ||
                    (e.Status == "Draft" && e.CoordinatorId == userId.Value));
            }
            else
            {
                query = query.Where(e => e.Status == "Published");
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(e => e.Status == status);
            }

            var useNpgsqlILike = db.Database.IsNpgsql();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = useNpgsqlILike
                    ? query.Where(e => EF.Functions.ILike(e.Title, pattern))
                    : query.Where(e => EF.Functions.Like(e.Title, pattern));
            }

            if (!string.IsNullOrWhiteSpace(city))
            {
                var cityPattern = $"%{city.Trim()}%";
                query = useNpgsqlILike
                    ? query.Where(e => EF.Functions.ILike(e.City, cityPattern))
                    : query.Where(e => EF.Functions.Like(e.City, cityPattern));
            }

            if (skillId.HasValue)
            {
                var targetSkillId = skillId.Value;
                query = query.Where(e => e.EventSkills.Any(es => es.SkillId == targetSkillId));
            }

            if (fromDate.HasValue)
            {
                var fromUtc = ToUtc(fromDate.Value);
                query = query.Where(e => e.EndDate >= fromUtc);
            }

            if (toDate.HasValue)
            {
                var toUtc = ToUtc(toDate.Value);
                query = query.Where(e => e.StartDate <= toUtc);
            }

            var total = await query.CountAsync();

            var orderedQuery = ApplySorting(query, sortBy, sortDir);

            var items = await orderedQuery
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Include(e => e.EventSkills)
                    .ThenInclude(es => es.Skill)
                .Include(e => e.Coordinator)
                .ToListAsync();

            return (items, total);
        }

        private static IOrderedQueryable<Event> ApplySorting(
            IQueryable<Event> query,
            string? sortBy,
            string? sortDir)
        {
            var normalizedSortBy = sortBy?.Trim().ToLowerInvariant();
            var normalizedSortDir = sortDir?.Trim().ToLowerInvariant();

            var isNewest = normalizedSortBy is "newest" or "createdat" or "created_at";

            var descending = normalizedSortDir switch
            {
                "desc" or "descending" => true,
                "asc" or "ascending" => false,
                _ => isNewest
            };

            if (isNewest)
            {
                return descending
                    ? query.OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
                    : query.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id);
            }

            return descending
                ? query.OrderByDescending(e => e.StartDate).ThenByDescending(e => e.Id)
                : query.OrderBy(e => e.StartDate).ThenBy(e => e.Id);
        }

        private static DateTime ToUtc(DateTime value)
        {
            return value.Kind == DateTimeKind.Utc
                ? value
                : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }

        public async Task<bool> HasAnySignupsAsync(int eventId) =>
            await db.ShiftSignups.AnyAsync(signup => signup.Shift!.EventId == eventId);

        public async Task DeleteAsync(Event @event)
        {
            // the service rejects deletion when signups exist, so the database hahahaha
            // cascade only removes shifts and event-skill joins in this path.
            db.Events.Remove(@event);
            await db.SaveChangesAsync();
        }

        public async Task<List<Skill>> GetSkillsByIdsAsync(IEnumerable<int> skillIds)
        {
            var distinctIds = skillIds.Distinct().ToList();
            return await db.Skills
                .Where(s => distinctIds.Contains(s.Id))
                .ToListAsync();
        }

        public async Task AddAsync(Event @event)
        {
            await db.Events.AddAsync(@event);
        }

        public async Task SaveChangesAsync()
        {
            await db.SaveChangesAsync();
        }
        public async Task<IReadOnlyCollection<int>> CancelOpenSignupsForEventAsync(int eventId, DateTime decisionAt)
        {
            var openSignups = await db.ShiftSignups
                .Include(signup => signup.Shift)
                .Where(signup =>
                    signup.Shift != null &&
                    signup.Shift.EventId == eventId &&
                    (signup.Status == ShiftSignupStatuses.Pending ||
                     signup.Status == ShiftSignupStatuses.Approved))
                .ToListAsync();

            foreach (var signup in openSignups)
            {
                ShiftSignupStateMachine.EnsureCanTransition(
                    signup.Status,
                    ShiftSignupStatuses.Cancelled,
                    $"Cannot cancel sign-up {signup.Id} from status '{signup.Status}'.");
                signup.Status = ShiftSignupStatuses.Cancelled;
                signup.DecisionAt = decisionAt;
            }

            // M75: only volunteers whose Pending/Approved signups were cancelled are recipients.
            return openSignups
                .Select(signup => signup.UserId)
                .Distinct()
                .ToList();
        }
    }
}