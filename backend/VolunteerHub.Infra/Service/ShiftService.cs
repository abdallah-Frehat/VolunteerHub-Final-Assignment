using FluentValidation;
using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.DTOs.Shifts;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Repositry;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Data;
namespace VolunteerHub.Infra.Service;

using System.Data;

public class ShiftService(AppDbContext db,
    IShiftRepository shiftRepository,
    IEventOwnershipGuard ownershipGuard,
    IValidator<CreateShiftRequestDto> createValidator,
    IValidator<UpdateShiftRequestDto> updateValidator, 
    INotificationDispatcher notificationDispatcher,
    IReminderScheduler reminderScheduler) : IShiftService
{
    private const string PublishedStatus = "Published";
    private const int MaxTitleLength = 150;

    public async Task<ShiftResponseDto> CreateShiftAsync(
        int eventId,
        CreateShiftRequestDto request)
    {
        var normalized = request with { Title = request.Title?.Trim() };

        await createValidator.ValidateAndThrowAsync(normalized);

        // The guard checks event existence first (404), then ownership (403),
        // and gives Admin the M46 bypass. The route EventId only identifies
        // which event to load; it is never treated as ownership evidence.
        var @event = await ownershipGuard.EnsureOwnerAsync(eventId);
        EventReadOnlyRule.EnsureEditable(@event);
        var startTime = ToUtc(normalized.StartTime);
        var endTime = ToUtc(normalized.EndTime);

        EnsureShiftFallsWithinEvent(startTime, endTime, @event);

        var shift = new Shift
        {
            EventId = @event.Id,
            Title = ResolveTitle(normalized.Title, @event),
            StartTime = startTime,
            EndTime = endTime,
            Capacity = normalized.Capacity
        };

        await shiftRepository.AddAsync(shift);

        return ToDto(shift, approvedSignups: 0, occupiedSignups: 0);
    }

    public async Task<ShiftResponseDto> UpdateShiftAsync(
        int shiftId,
        UpdateShiftRequestDto request)
    {
        var shift = await shiftRepository.GetByIdAsync(shiftId)
            ?? throw new NotFoundException($"Shift {shiftId} was not found.");

        var normalized = request with { Title = request.Title?.Trim() };

        await updateValidator.ValidateAndThrowAsync(normalized);

        // The parent Event comes from the persisted Shift, never from the
        // request body, so ownership cannot be reassigned by a client.
        var @event = await ownershipGuard.EnsureOwnerAsync(shift.EventId);
        EventReadOnlyRule.EnsureEditable(@event);
        var startTime = ToUtc(normalized.StartTime);
        var endTime = ToUtc(normalized.EndTime);

        EnsureShiftFallsWithinEvent(startTime, endTime, @event);

        // Approvals hold the same shift-row lock, so an approval and a capacity
        // reduction cannot both validate against stale state. READ COMMITTED makes
        // the reads after the lock see every approval committed while waiting for it.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted)
            : null;

        await LockShiftRowAsync(shift.Id);

        // The tracked entity was read before the lock.
        await db.Entry(shift).ReloadAsync();
        if (db.Entry(shift).State == EntityState.Detached)
        {
            throw new NotFoundException($"Shift {shiftId} was not found.");
        }

        var approvedSignups = await shiftRepository.CountApprovedAsync(shift.Id);
        var occupiedSignups = await shiftRepository.CountOccupiedAsync(shift.Id);

        // Section 5.2: a Published event's shifts cannot be shortened below
        // the number of Approved + Attended volunteers. Draft events are not restricted.
        if (string.Equals(@event.Status, PublishedStatus, StringComparison.OrdinalIgnoreCase) &&
            normalized.Capacity < occupiedSignups)
        {
            throw new BadRequestException(
                $"Capacity cannot be reduced below the {occupiedSignups} approved or attended volunteer(s) for a published event.");
        }

        var timeChanged = shift.StartTime != startTime || shift.EndTime != endTime;
        shift.StartTime = startTime;
        shift.EndTime = endTime;
        shift.Capacity = normalized.Capacity;

        if (!string.IsNullOrWhiteSpace(normalized.Title))
        {
            shift.Title = ResolveTitle(normalized.Title, @event);
        }

        await shiftRepository.SaveChangesAsync();

        if (transaction is not null)
        {
            await transaction.CommitAsync();
        }

        if (timeChanged)
        {
            await notificationDispatcher.DispatchEventChangedAsync(
                @event, $"time of the shift \"{shift.Title}\"", shift.Id);
        }

        return ToDto(shift, approvedSignups, occupiedSignups);
    }

    private static void EnsureShiftFallsWithinEvent(
        DateTime startTime,
        DateTime endTime,
        Event @event)
    {
        if (startTime < @event.StartDate || endTime > @event.EndDate)
        {
            throw new BadRequestException(
                "Shift start and end times must fall within the event dates.");
        }
    }

    private static string ResolveTitle(string? requestedTitle, Event @event)
    {
        var title = string.IsNullOrWhiteSpace(requestedTitle)
            ? @event.Title
            : requestedTitle.Trim();

        if (string.IsNullOrWhiteSpace(title))
        {
            title = "Shift";
        }

        return title.Length <= MaxTitleLength
            ? title
            : title[..MaxTitleLength];
    }

    private static ShiftResponseDto ToDto(Shift shift, int approvedSignups, int occupiedSignups)
    {
        var placesLeft = ShiftCapacityCalculator.PlacesLeft(
            shift.Capacity,
            occupiedSignups);

        return new ShiftResponseDto(
            shift.Id,
            shift.EventId,
            shift.Title,
            shift.StartTime,
            shift.EndTime,
            shift.Capacity,
            approvedSignups,
            placesLeft);
    }

    private static DateTime ToUtc(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
        {
            return value;
        }

        if (value.Kind == DateTimeKind.Local)
        {
            return value.ToUniversalTime();
        }

        return DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    //shift signup 

    public async Task<ShiftSignupResponseDto> SignUpAsync(int shiftId, int userId)
    {
        var shift = await shiftRepository.GetByIdAsync(shiftId)
            ?? throw new NotFoundException($"Shift {shiftId} was not found.");

        // M67/FR-11/Section 5.2: only shifts belonging to a Published event
        // accept new signups. Read the persisted Event status (never client input).
        var parentEvent = await db.Events
            .AsNoTracking()
            .Select(e => new { e.Id, e.Status })
            .FirstOrDefaultAsync(e => e.Id == shift.EventId)
            ?? throw new NotFoundException($"Event {shift.EventId} was not found.");

        if (!string.Equals(parentEvent.Status, "Published", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException(
                $"Sign-ups are only allowed for Published events. Current event status: '{parentEvent.Status}'.");
        }

        var now = DateTime.UtcNow;
        if (shift.StartTime <= now)
        {
            throw new BadRequestException("Cannot sign up for a shift that has already started.");
        }

        var occupiedCount = await shiftRepository.CountOccupiedAsync(shift.Id);
        if (occupiedCount >= shift.Capacity)
        {
            throw new ConflictException($"Shift {shiftId} is already full.");
        }

        var hasOverlap = await shiftRepository.HasApprovedOverlapAsync(
            userId,
            shift.Id,
            shift.StartTime,
            shift.EndTime);

        if (hasOverlap)
        {
            throw new ConflictException(
                "You already have an approved or attended sign-up for an overlapping shift.");
        }

        var signup = new ShiftSignup
        {
            ShiftId = shift.Id,
            UserId = userId,
            Status = ShiftSignupStatuses.Pending,
            SignedUpAt = now
        };

        try
        {
            await shiftRepository.AddSignupAsync(signup);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new ConflictException(
                $"User {userId} has already signed up for shift {shiftId}.");
        }
        await notificationDispatcher.DispatchNewSignupAsync(signup, shift);

        return new ShiftSignupResponseDto(
            signup.Id,
            signup.ShiftId,
            signup.UserId,
            signup.Status,
            signup.SignedUpAt);
    }
    public async Task<IReadOnlyList<MyShiftItemDto>> GetMyShiftsAsync(
        int userId,
        DateTime? from,
        DateTime? to)
    {
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            throw new BadRequestException("'to' must not be before 'from'.");
        }

        // Shift start/end times are stored as UTC (timestamp with time zone).
        // Follow ReportService's calendar-day convention: 'from' and 'to' are
        // UTC dates, both inclusive, converted to [from.Date, to.Date.AddDays(1)).
        var fromUtc = from.HasValue
            ? DateTime.SpecifyKind(from.Value.Date, DateTimeKind.Utc)
            : (DateTime?)null;
        var toExclusiveUtc = to.HasValue
            ? DateTime.SpecifyKind(to.Value.Date, DateTimeKind.Utc).AddDays(1)
            : (DateTime?)null;

        var signups = await shiftRepository.GetByUserIdAsync(userId, fromUtc, toExclusiveUtc);
        var shiftIds = signups.Select(signup => signup.ShiftId).Distinct().ToList();
        var approvedCounts = await shiftRepository.GetApprovedCountsAsync(shiftIds);
        var occupiedCounts = await shiftRepository.GetOccupiedCountsAsync(shiftIds);

        return signups.Select(signup =>
        {
            var shift = signup.Shift!;
            var @event = shift.Event!;
            var approved = approvedCounts.GetValueOrDefault(shift.Id);
            var occupied = occupiedCounts.GetValueOrDefault(shift.Id);

            return new MyShiftItemDto(
                ShiftSignupId: signup.Id,
                UserId: signup.UserId,
                ShiftId: shift.Id,
                ShiftTitle: shift.Title,
                ShiftStartTime: shift.StartTime,
                ShiftEndTime: shift.EndTime,
                EventId: @event.Id,
                EventTitle: @event.Title,
                EventLocation: @event.Location,
                EventCity: @event.City,
                Status: signup.Status,
                SignedUpAt: signup.SignedUpAt,
                DecisionReason: signup.DecisionReason,
                Capacity: shift.Capacity,
                ApprovedSignups: approved,
                PlacesLeft: ShiftCapacityCalculator.PlacesLeft(shift.Capacity, occupied),
                GroupLink: signup.Status is ShiftSignupStatuses.Approved or ShiftSignupStatuses.Attended
                    ? @event.GroupLink
                    : null);
        }).ToList();
    }

    public async Task<IReadOnlyList<ShiftSignupResponseDto>> GetPendingSignupsAsync(int eventId)
    {
        // Checks event existence (404) and coordinator ownership / admin access (403).
        await ownershipGuard.EnsureOwnerAsync(eventId);

        var signups = await shiftRepository.GetPendingByEventIdAsync(eventId);

        return signups
            .Select(signup => new ShiftSignupResponseDto(
                signup.Id,
                signup.ShiftId,
                signup.UserId,
                signup.Status,
                signup.SignedUpAt))
            .ToList();
    }
    public async Task<IReadOnlyList<ShiftRosterEntryDto>> GetShiftRosterAsync(int shiftId)
    {
        var shift = await shiftRepository.GetByIdAsync(shiftId)
            ?? throw new NotFoundException($"Shift {shiftId} was not found.");

        // Admin bypasses ownership; a Coordinator must own the parent event.
        await ownershipGuard.EnsureOwnerAsync(shift.EventId);

        var signups = await shiftRepository.GetRosterByShiftIdAsync(shift.Id);

        return signups.Select(signup => new ShiftRosterEntryDto(
            SignupId: signup.Id,
            VolunteerId: signup.UserId,
            FullName: signup.User?.FullName ?? string.Empty,
            Status: signup.Status,
            SignedUpAt: signup.SignedUpAt,
            CheckInTime: signup.CheckInTime,
            HoursCredited: signup.HoursCredited,
            ShiftId: shift.Id,
            ShiftTitle: shift.Title,
            ShiftStartTime: shift.StartTime,
            ShiftEndTime: shift.EndTime)).ToList();
    }

    public async Task<ShiftSignupResponseDto> ApproveSignupAsync(int signupId)
    {
        var existing = await shiftRepository.GetSignupByIdAsync(signupId)
            ?? throw new NotFoundException($"Shift signup {signupId} was not found.");

        var targetEventId = existing.Shift?.EventId
            ?? throw new NotFoundException($"Shift {existing.ShiftId} was not found.");

        await ownershipGuard.EnsureOwnerAsync(targetEventId);

        ShiftSignup signup;
        try
        {
            signup = await ApproveInTransactionAsync(signupId);
        }
        catch (Exception ex) when (IsConcurrencyConflict(ex))
        {
            throw new ConflictException(
                "Concurrent approval conflict detected. Please retry.");
        }

        await notificationDispatcher.DispatchSignupApprovedAsync(signup, signup.Shift!);
        await reminderScheduler.ScheduleShiftReminderAsync(signup, signup.Shift!);

        return new ShiftSignupResponseDto(
            signup.Id,
            signup.ShiftId,
            signup.UserId,
            signup.Status,
            signup.SignedUpAt);
    }

    private async Task<ShiftSignup> ApproveInTransactionAsync(int signupId)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        var signup = await db.ShiftSignups
            .Include(s => s.Shift)
            .FirstOrDefaultAsync(s => s.Id == signupId)
            ?? throw new NotFoundException($"Shift signup {signupId} was not found.");

        var shift = signup.Shift
            ?? throw new NotFoundException($"Shift {signup.ShiftId} was not found.");

        await LockShiftRowAsync(shift.Id);

        // Both entities were already tracked before the transaction started, and EF
        // keeps their old values, so read the capacity and status again under the lock.
        await db.Entry(shift).ReloadAsync();
        await db.Entry(signup).ReloadAsync();

        ShiftSignupStateMachine.EnsureCanTransition(
            signup.Status,
            ShiftSignupStatuses.Approved,
            $"Only pending sign-ups can be approved. Current status: {signup.Status}.");

        var occupiedCount = await db.ShiftSignups.CountAsync(s =>
            s.ShiftId == shift.Id &&
            (s.Status == ShiftSignupStatuses.Approved ||
             s.Status == ShiftSignupStatuses.Attended));

        if (occupiedCount >= shift.Capacity)
        {
            throw new ConflictException($"Shift {shift.Id} is already full.");
        }

        var hasOverlap = await db.ShiftSignups.AnyAsync(s =>
            s.UserId == signup.UserId &&
            s.ShiftId != shift.Id &&
            (s.Status == ShiftSignupStatuses.Approved ||
             s.Status == ShiftSignupStatuses.Attended) &&
            s.Shift != null &&
            s.Shift.StartTime < shift.EndTime &&
            s.Shift.EndTime > shift.StartTime);

        if (hasOverlap)
        {
            throw new ConflictException(
                "Volunteer already has an approved or attended sign-up for an overlapping shift.");
        }

        signup.Status = ShiftSignupStatuses.Approved;
        signup.DecisionAt = DateTime.UtcNow;

        await db.SaveChangesAsync();

        if (transaction is not null)
        {
            await transaction.CommitAsync();
        }

        return signup;
    }

    // Shared by approvals and capacity updates. Only PostgreSQL supports FOR UPDATE.
    private async Task LockShiftRowAsync(int shiftId)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT "Id" FROM "Shifts" WHERE "Id" = {shiftId} FOR UPDATE""");
        }
    }

    public async Task<ShiftSignupResponseDto> RejectSignupAsync(int signupId, string? reason = null)
    {
        var existing = await shiftRepository.GetSignupByIdAsync(signupId)
            ?? throw new NotFoundException($"Shift signup {signupId} was not found.");

        var targetEventId = existing.Shift?.EventId
            ?? throw new NotFoundException($"Shift {existing.ShiftId} was not found.");

        await ownershipGuard.EnsureOwnerAsync(targetEventId);

        var signup = await db.ShiftSignups
            .Include(s => s.Shift)
            .FirstOrDefaultAsync(s => s.Id == signupId)
            ?? throw new NotFoundException($"Shift signup {signupId} was not found.");

        ShiftSignupStateMachine.EnsureCanTransition(
            signup.Status,
            ShiftSignupStatuses.Rejected,
            $"Only pending sign-ups can be rejected. Current status: {signup.Status}.");

        var normalizedReason = string.IsNullOrWhiteSpace(reason)
            ? null
            : reason.Trim();

        signup.Status = ShiftSignupStatuses.Rejected;
        signup.DecisionAt = DateTime.UtcNow;
        signup.DecisionReason = normalizedReason;

        await db.SaveChangesAsync();

        var shift = signup.Shift ?? existing.Shift!;
        await notificationDispatcher.DispatchSignupRejectedAsync(signup, shift, normalizedReason);

        return new ShiftSignupResponseDto(
            signup.Id,
            signup.ShiftId,
            signup.UserId,
            signup.Status,
            signup.SignedUpAt,
            signup.DecisionReason);
    }

    public async Task<ShiftSignupResponseDto> CancelSignupAsync(int signupId, int userId)
    {
        var providerName = db.Database.ProviderName ?? string.Empty;

        var supportsTransactions = db.Database.IsRelational() &&
            !string.Equals(
                providerName,
                "Microsoft.EntityFrameworkCore.InMemory",
                StringComparison.OrdinalIgnoreCase);

        var supportsRowLocking = providerName.Contains(
            "Npgsql",
            StringComparison.OrdinalIgnoreCase);

        await using var transaction = supportsTransactions
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        var signup = await db.ShiftSignups
            .Include(s => s.Shift)
            .FirstOrDefaultAsync(s => s.Id == signupId)
            ?? throw new NotFoundException($"Shift signup {signupId} was not found.");

        if (signup.UserId != userId)
        {
            throw new ForbiddenException("You can only cancel your own shift sign-up.");
        }

        var shift = signup.Shift
            ?? throw new NotFoundException($"Shift {signup.ShiftId} was not found.");

        if (supportsRowLocking)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT "Id" FROM "Shifts" WHERE "Id" = {shift.Id} FOR UPDATE""");
        }

        ShiftSignupStateMachine.EnsureCanTransition(
            signup.Status,
            ShiftSignupStatuses.Cancelled,
            $"Only pending or approved sign-ups can be cancelled. Current status: {signup.Status}.");

        var now = DateTime.UtcNow;
        if (shift.StartTime - now < TimeSpan.FromHours(24))
        {
            throw new BadRequestException(
                "Sign-ups can only be cancelled up to 24 hours before the shift starts.");
        }

        signup.Status = ShiftSignupStatuses.Cancelled;
        signup.DecisionAt = now;

        try
        {
            await db.SaveChangesAsync();

            if (transaction is not null)
            {
                await transaction.CommitAsync();
            }
        }
        catch (DbUpdateException ex) when (IsSerializationFailure(ex))
        {
            throw new ConflictException(
                "Concurrent cancellation conflict detected. Please retry.");
        }

        await notificationDispatcher.DispatchSignupCancelledAsync(signup);

        return new ShiftSignupResponseDto(
            signup.Id,
            signup.ShiftId,
            signup.UserId,
            signup.Status,
            signup.SignedUpAt,
            signup.DecisionReason);
    }

    // PostgreSQL can report the conflict from the lock, a read, the save or the
    // commit, and EF may wrap it, so look through the whole exception chain.
    private static bool IsConcurrencyConflict(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException postgres)
            {
                return postgres.SqlState is Npgsql.PostgresErrorCodes.SerializationFailure
                    or Npgsql.PostgresErrorCodes.DeadlockDetected;
            }
        }

        return false;
    }

    private static bool IsSerializationFailure(DbUpdateException ex)
    {
        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains("40001", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("could not serialize access", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        // Prefer the typed PostgreSQL unique-violation signal; fall back to the
        // stable index name / SQLSTATE text for other providers.
        for (var current = ex.InnerException; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException postgres)
            {
                return string.Equals(
                        postgres.SqlState,
                        Npgsql.PostgresErrorCodes.UniqueViolation,
                        StringComparison.Ordinal)
                    && string.Equals(
                        postgres.ConstraintName,
                        "IX_ShiftSignups_ShiftId_UserId",
                        StringComparison.Ordinal);
            }
        }

        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains(Npgsql.PostgresErrorCodes.UniqueViolation, StringComparison.OrdinalIgnoreCase) ||
               message.Contains("IX_ShiftSignups_ShiftId_UserId", StringComparison.OrdinalIgnoreCase) ||
               message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase);
    }
}