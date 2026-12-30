using Microsoft.EntityFrameworkCore;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service
{
    public sealed class ShiftNoShowService(AppDbContext db) : IShiftNoShowService
    {
        public async Task TransitionSignupToNoShowAsync(
            int signupId,
            DateTime? asOfUtc = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var signup = await db.ShiftSignups
                .Include(ss => ss.Shift)
                .FirstOrDefaultAsync(ss => ss.Id == signupId, cancellationToken)
                ?? throw new NotFoundException($"Shift signup {signupId} was not found.");

            // M73 / Section 5.1: NoShow is only reachable from Approved.
            ShiftSignupStateMachine.EnsureCanTransition(
                signup.Status,
                ShiftSignupStatuses.NoShow,
                $"Only '{ShiftSignupStatuses.Approved}' signups can transition to '{ShiftSignupStatuses.NoShow}'. Current status: '{signup.Status}'.");

            if (signup.CheckInTime.HasValue)
            {
                throw new BadRequestException(
                    "Cannot mark signup as NoShow because check-in has already been recorded.");
            }

            var shift = signup.Shift
                ?? throw new NotFoundException($"Shift {signup.ShiftId} was not found.");

            var now = asOfUtc.HasValue ? ToUtc(asOfUtc.Value) : DateTime.UtcNow;

            if (now <= shift.EndTime)
            {
                throw new BadRequestException(
                    "Cannot mark signup as NoShow before the shift has ended.");
            }

            // Explicitly ensure no hours are credited and profile TotalHours is untouched.
            signup.HoursCredited = 0m;
            signup.Status = ShiftSignupStatuses.NoShow;

            await db.SaveChangesAsync(cancellationToken);
        }

        private static DateTime ToUtc(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }
}