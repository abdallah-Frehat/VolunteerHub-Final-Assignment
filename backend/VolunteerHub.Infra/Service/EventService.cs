using FluentValidation;
using VolunteerHub.Core.Constants;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Security;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Core.Services
{
    public class EventService(
        IEventRepository eventRepository,
        IShiftRepository shiftRepository,
        ICurrentUser currentUser,
        IValidator<CreateEventRequestDto> createEventValidator,
        IValidator<UpdateEventRequestDto> updateEventValidator,
        IEventOwnershipGuard ownershipGuard,
        INotificationDispatcher notificationDispatcher) : IEventService
    {
        private const int DefaultPageSize = 10;
        private const int MaxPageSize = 50;
        private static readonly string[] ValidEventStatuses =
            [EventStatuses.Draft, EventStatuses.Published, EventStatuses.Completed, EventStatuses.Cancelled];

        public async Task<EventResponseDto> CreateEventAsync(CreateEventRequestDto request)
        {
            var validationResult = await createEventValidator.ValidateAsync(request);
            if (!validationResult.IsValid)
            {
                var errors = string.Join(" ", validationResult.Errors.Select(e => e.ErrorMessage));
                throw new BadRequestException(errors);
            }

            var distinctSkillIds = request.RequiredSkillIds.Distinct().ToList();
            var skills = await eventRepository.GetSkillsByIdsAsync(distinctSkillIds);

            if (skills.Count != distinctSkillIds.Count)
            {
                var foundIds = skills.Select(s => s.Id).ToHashSet();
                var missingIds = distinctSkillIds.Where(id => !foundIds.Contains(id));
                throw new BadRequestException($"Invalid skill IDs: {string.Join(", ", missingIds)}.");
            }

            var startDateUtc = ToUtc(request.StartDate);
            var endDateUtc = ToUtc(request.EndDate);

            var newEvent = new Event
            {
                Title = request.Title.Trim(),
                Description = request.Description.Trim(),
                Location = request.Location.Trim(),
                City = request.City.Trim(),
                StartDate = startDateUtc,
                EndDate = endDateUtc,
                CoverImageUrl = string.IsNullOrWhiteSpace(request.CoverImageUrl)
                    ? null
                    : request.CoverImageUrl.Trim(),
                GroupLink = NormalizeLink(request.GroupLink),
                Status = "Draft",
                CreatedAt = DateTime.UtcNow,
                CoordinatorId = currentUser.UserId,
                EventSkills = skills.Select(skill => new EventSkill
                {
                    SkillId = skill.Id,
                    Skill = skill
                }).ToList()
            };

            await eventRepository.AddAsync(newEvent);
            await eventRepository.SaveChangesAsync();

            return MapToResponseDto(newEvent, includeGroupLink: true);
        }

        public async Task<EventResponseDto> GetEventByIdAsync(int id)
        {
            var ev = await eventRepository.GetByIdAsync(id)
                ?? throw new NotFoundException($"Event with ID {id} was not found.");

            if (ev.Status == "Draft")
            {
                int? userId = null;
                string? role = null;

                try
                {
                    role = currentUser.Role;
                    userId = currentUser.UserId;
                }
                catch (UnauthorizedException)
                {
                    throw new ForbiddenException("You do not have permission to view this draft event.");
                }

                var isAdmin = string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);
                var isOwner = userId.HasValue && ev.CoordinatorId == userId.Value;

                if (!isAdmin && !isOwner)
                {
                    throw new ForbiddenException("You do not have permission to view this draft event.");
                }
            }

            var (approvedCounts, occupiedCounts) = await GetShiftSignupCountsAsync(ev);
            return MapToResponseDto(ev, approvedCounts, occupiedCounts, IsManagedByCaller(ev));
        }

        // The event page is public, so the group link goes only to the staff who manage the event.
        // Approved volunteers receive it with their own shifts (GET /api/me/shifts).
        private bool IsManagedByCaller(Event ev)
        {
            try
            {
                return string.Equals(currentUser.Role, Roles.Admin, StringComparison.OrdinalIgnoreCase) ||
                    (string.Equals(currentUser.Role, Roles.Coordinator, StringComparison.OrdinalIgnoreCase) &&
                     ev.CoordinatorId == currentUser.UserId);
            }
            catch (UnauthorizedException)
            {
                return false;
            }
        }

        private static string? NormalizeLink(string? link) =>
            string.IsNullOrWhiteSpace(link) ? null : link.Trim();

        public async Task<PageResult<EventResponseDto>> GetVisibleEventsAsync(
            int? userId = null,
            string? role = null,
            int page = 1,
            int pageSize = DefaultPageSize,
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
            var normalizedPage = page < 1 ? 1 : page;
            var normalizedPageSize = pageSize < 1
                ? DefaultPageSize
                : Math.Min(pageSize, MaxPageSize);
            var normalizedStatus = NormalizeStatus(status);

            int? resolvedUserId = userId;
            string? resolvedRole = role;

            if (resolvedUserId is null || string.IsNullOrWhiteSpace(resolvedRole))
            {
                try
                {
                    resolvedRole ??= currentUser.Role;
                    resolvedUserId ??= currentUser.UserId;
                }
                catch (UnauthorizedException)
                {
                    resolvedRole = null;
                    resolvedUserId = null;
                }
            }

            if (mine == true)
            {
                var isStaff =
                    string.Equals(resolvedRole, Roles.Admin, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(resolvedRole, Roles.Coordinator, StringComparison.OrdinalIgnoreCase);

                if (!isStaff)
                {
                    if (string.IsNullOrWhiteSpace(resolvedRole))
                    {
                        throw new UnauthorizedException(
                            "Authentication is required to list managed events.");
                    }

                    throw new ForbiddenException(
                        "Only coordinators and admins can list managed events.");
                }
            }

            var (events, total) = await eventRepository.GetVisibleEventsAsync(
                resolvedUserId,
                resolvedRole,
                normalizedPage,
                normalizedPageSize,
                search,
                city,
                skillId,
                fromDate,
                toDate,
                sortBy,
                sortDir,
                normalizedStatus,
                mine);

            var items = events.Select(item => MapToResponseDto(item)).ToList();

            return new PageResult<EventResponseDto>(items, normalizedPage, normalizedPageSize, total);
        }

        public async Task<EventResponseDto> UpdateEventAsync(int id, UpdateEventRequestDto request)
        {
            var existingEvent = await ownershipGuard.EnsureOwnerAsync(id);
            EventReadOnlyRule.EnsureEditable(existingEvent);
            var validationResult = await updateEventValidator.ValidateAsync(request);
            if (!validationResult.IsValid)
            {
                var errors = string.Join(" ", validationResult.Errors.Select(e => e.ErrorMessage));
                throw new BadRequestException(errors);
            }

            if (!string.Equals(existingEvent.Status, "Draft", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(existingEvent.Status, "Published", StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException($"Events with status '{existingEvent.Status}' cannot be edited.");
            }

            var startUtc = ToUtc(request.StartDate);
            var endUtc = ToUtc(request.EndDate);

            if (endUtc <= startUtc)
            {
                throw new BadRequestException("EndDate must be after StartDate.");
            }

            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                var requestedStatus = request.Status.Trim();

                if (!string.Equals(requestedStatus, "Draft", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(requestedStatus, "Published", StringComparison.OrdinalIgnoreCase))
                {
                    throw new BadRequestException($"Invalid target status '{requestedStatus}'.");
                }

                if (string.Equals(existingEvent.Status, "Published", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(requestedStatus, "Draft", StringComparison.OrdinalIgnoreCase))
                {
                    throw new BadRequestException("A published event cannot be reverted back to Draft.");
                }

                if (string.Equals(requestedStatus, "Published", StringComparison.OrdinalIgnoreCase) &&
                    existingEvent.Shifts.Count == 0)
                {
                    throw new BadRequestException("A published event must have at least one shift.");
                }

                existingEvent.Status = string.Equals(requestedStatus, "Published", StringComparison.OrdinalIgnoreCase)
                    ? "Published"
                    : "Draft";
            }

            var distinctSkillIds = (request.RequiredSkillIds ?? [])
                .Distinct()
                .ToList();

            var skills = distinctSkillIds.Count > 0
                ? await eventRepository.GetSkillsByIdsAsync(distinctSkillIds)
                : [];

            if (skills.Count != distinctSkillIds.Count)
            {
                var foundIds = skills.Select(s => s.Id).ToHashSet();
                var missingIds = distinctSkillIds.Where(skillId => !foundIds.Contains(skillId));
                throw new BadRequestException($"Invalid skill IDs: {string.Join(", ", missingIds)}.");
            }

            var changes = DescribeChanges(existingEvent, request, startUtc, endUtc);

            existingEvent.Title = request.Title.Trim();
            existingEvent.Description = request.Description.Trim();
            existingEvent.Location = request.Location.Trim();
            existingEvent.City = request.City.Trim();
            existingEvent.StartDate = startUtc;
            existingEvent.EndDate = endUtc;
            existingEvent.CoverImageUrl = string.IsNullOrWhiteSpace(request.CoverImageUrl)
                ? null
                : request.CoverImageUrl.Trim();
            existingEvent.GroupLink = NormalizeLink(request.GroupLink);

            existingEvent.EventSkills.Clear();
            foreach (var skill in skills)
            {
                existingEvent.EventSkills.Add(new EventSkill
                {
                    EventId = existingEvent.Id,
                    Event = existingEvent,
                    SkillId = skill.Id,
                    Skill = skill
                });
            }

            await eventRepository.SaveChangesAsync();

            if (changes.Count > 0)
            {
                await notificationDispatcher.DispatchEventChangedAsync(existingEvent, string.Join(", ", changes));
            }

            return MapToResponseDto(existingEvent, includeGroupLink: true);
        }

        /// <summary>What a volunteer who already asked for a shift needs to hear about.</summary>
        private static List<string> DescribeChanges(
            Event current, UpdateEventRequestDto request, DateTime startUtc, DateTime endUtc)
        {
            var changes = new List<string>();
            if (current.Title != request.Title.Trim()) changes.Add("name");
            if (current.StartDate != startUtc || current.EndDate != endUtc) changes.Add("date and time");
            if (current.Location != request.Location.Trim() || current.City != request.City.Trim()) changes.Add("location");
            if (current.Description != request.Description.Trim()) changes.Add("description");
            return changes;
        }

        public async Task<EventResponseDto> PublishEventAsync(int id)
        {
            // M46 guard: existence is checked before the Admin bypass, and a
            // Coordinator can only publish an event they own.
            var existingEvent = await ownershipGuard.EnsureOwnerAsync(id);

            if (!string.Equals(existingEvent.Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException(
                    $"Only Draft events can be published. Current status: '{existingEvent.Status}'.");
            }

            if (existingEvent.Shifts.Count == 0)
            {
                throw new BadRequestException(
                    "An event must have at least one shift before it can be published.");
            }

            existingEvent.Status = "Published";
            await eventRepository.SaveChangesAsync();

            var (approvedCounts, occupiedCounts) = await GetShiftSignupCountsAsync(existingEvent);
            return MapToResponseDto(existingEvent, approvedCounts, occupiedCounts, includeGroupLink: true);
        }

        public async Task DeleteEventAsync(int id)
        {
            var existingEvent = await ownershipGuard.EnsureOwnerAsync(id);

            if (await eventRepository.HasAnySignupsAsync(id))
            {
                throw new ConflictException(
                    "This event has sign-ups and cannot be deleted. Cancel the event instead.");
            }

            await eventRepository.DeleteAsync(existingEvent);
        }

        private async Task<(IReadOnlyDictionary<int, int> Approved, IReadOnlyDictionary<int, int> Occupied)>
            GetShiftSignupCountsAsync(Event @event)
        {
            if (@event.Shifts.Count == 0)
            {
                return (new Dictionary<int, int>(), new Dictionary<int, int>());
            }

            var shiftIds = @event.Shifts
                .Select(shift => shift.Id)
                .ToList();

            var approved = await shiftRepository.GetApprovedCountsAsync(shiftIds);
            var occupied = await shiftRepository.GetOccupiedCountsAsync(shiftIds);
            return (approved, occupied);
        }

        private static string? NormalizeStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return null;
            }

            var trimmed = status.Trim();
            var canonical = ValidEventStatuses
                .FirstOrDefault(valid => string.Equals(valid, trimmed, StringComparison.OrdinalIgnoreCase));

            if (canonical is null)
            {
                throw new BadRequestException(
                    $"Invalid status '{trimmed}'. Supported statuses: {string.Join(", ", ValidEventStatuses)}.");
            }

            return canonical;
        }

        private static DateTime ToUtc(DateTime dateTime)
        {
            if (dateTime.Kind == DateTimeKind.Utc)
                return dateTime;

            if (dateTime.Kind == DateTimeKind.Local)
                return dateTime.ToUniversalTime();

            return DateTime.SpecifyKind(dateTime, DateTimeKind.Utc);
        }

        private static EventResponseDto MapToResponseDto(
            Event ev,
            IReadOnlyDictionary<int, int>? approvedCounts = null,
            IReadOnlyDictionary<int, int>? occupiedCounts = null,
            bool includeGroupLink = false)
        {
            approvedCounts ??= new Dictionary<int, int>();
            occupiedCounts ??= new Dictionary<int, int>();

            return new EventResponseDto
            {
                Id = ev.Id,
                Title = ev.Title,
                Description = ev.Description,
                Location = ev.Location,
                City = ev.City,
                StartDate = ev.StartDate,
                EndDate = ev.EndDate,
                CoverImageUrl = ev.CoverImageUrl,
                GroupLink = includeGroupLink ? ev.GroupLink : null,
                Status = ev.Status,
                CreatedAt = ev.CreatedAt,
                CoordinatorId = ev.CoordinatorId,
                CoordinatorName = ev.Coordinator?.FullName,
                RequiredSkills = ev.EventSkills
                    .Where(es => es.Skill != null)
                    .Select(es => new EventSkillDto
                    {
                        Id = es.Skill!.Id,
                        Name = es.Skill.Name
                    })
                    .ToList(),
                Shifts = ev.Shifts
                    .OrderBy(shift => shift.StartTime)
                    .Select(shift =>
                    {
                        var approved = approvedCounts.TryGetValue(shift.Id, out var count)
                            ? count
                            : 0;
                        var occupied = occupiedCounts.TryGetValue(shift.Id, out var occupiedCount)
                            ? occupiedCount
                            : 0;

                        return new ShiftResponseDto(
                            shift.Id,
                            shift.EventId,
                            shift.Title,
                            shift.StartTime,
                            shift.EndTime,
                            shift.Capacity,
                            approved,
                            ShiftCapacityCalculator.PlacesLeft(shift.Capacity, occupied));
                    })
                    .ToList()
            };

        }
        public async Task<EventResponseDto> CancelEventAsync(int id)
        {
            var existingEvent = await ownershipGuard.EnsureOwnerAsync(id);

            var canCancel =
                string.Equals(existingEvent.Status, "Draft", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(existingEvent.Status, "Published", StringComparison.OrdinalIgnoreCase);

            if (!canCancel)
            {
                throw new ConflictException(
                    $"Only Draft or Published events can be cancelled. Current status: '{existingEvent.Status}'.");
            }

            existingEvent.Status = "Cancelled";
            var affectedVolunteerIds = await eventRepository.CancelOpenSignupsForEventAsync(existingEvent.Id, DateTime.UtcNow);
            await eventRepository.SaveChangesAsync();
            // M75: pass affected volunteer IDs (Pending/Approved signups cancelled by this operation).
            await notificationDispatcher.DispatchEventCancelledAsync(existingEvent, affectedVolunteerIds);
            var (approvedCounts, occupiedCounts) = await GetShiftSignupCountsAsync(existingEvent);
            return MapToResponseDto(existingEvent, approvedCounts, occupiedCounts, includeGroupLink: true);
        }
    }

}