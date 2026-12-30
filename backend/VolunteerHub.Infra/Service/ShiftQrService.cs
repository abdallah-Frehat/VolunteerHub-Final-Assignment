using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System;
using System.Security.Cryptography;
using System.Text;
using VolunteerHub.Core.DTOs;
using VolunteerHub.Core.Entities;
using VolunteerHub.Core.Exceptions;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Data;

namespace VolunteerHub.Infra.Service
{
    public class ShiftQrService(
        AppDbContext db,
        IQrCodeService qrCodeService,
        IConfiguration configuration,
        IEventOwnershipGuard ownershipGuard) : IShiftQrService
    {
        public async Task<byte[]> GetShiftQrAsync(
            int shiftId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var shift = await db.Shifts
                .FirstOrDefaultAsync(s => s.Id == shiftId, cancellationToken);

            if (shift is null)
            {
                throw new NotFoundException(
                    $"Shift with id {shiftId} was not found");
            }

            // M66: the parent Event comes from persisted data and the reusable
            // guard enforces the 404-before-403/Admin rule for show-QR.
            await ownershipGuard.EnsureOwnerAsync(shift.EventId);

            var now = DateTime.UtcNow;

            // Generate a new QR code if there is no current token
            // or the current token has expired.
            if (string.IsNullOrEmpty(shift.QrToken) ||
                !shift.QrTokenExpiresAt.HasValue ||
                now >= shift.QrTokenExpiresAt.Value)
            {
                if (!string.IsNullOrEmpty(shift.QrToken))
                {
                    shift.PreviousQrToken = shift.QrToken;
                    shift.PreviousQrTokenExpiresAt = now.AddSeconds(10);
                }
                else
                {
                    shift.PreviousQrToken = null;
                    shift.PreviousQrTokenExpiresAt = null;
                }

                shift.QrToken = Convert.ToHexString(
                    RandomNumberGenerator.GetBytes(32));

                shift.QrTokenExpiresAt = now.AddSeconds(30);

                await db.SaveChangesAsync(cancellationToken);
            }

            var baseUrl = configuration["Frontend:BaseUrl"]?.TrimEnd('/')
                          ?? "http://localhost:4200";

            var payload =
                $"{baseUrl}/check-in?shift={shift.Id}&token={Uri.EscapeDataString(shift.QrToken)}";

            return qrCodeService.GeneratePng(payload);
        }

        public async Task<ShiftCheckInResponse> CheckInAsync(
            int shiftId,
            int currentUserId,
            string token,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(token))
            {
                throw new BadRequestException("QR token is required.");
            }

            var shift = await db.Shifts
                .FirstOrDefaultAsync(
                    s => s.Id == shiftId,
                    cancellationToken);

            if (shift is null)
            {
                throw new NotFoundException(
                    $"Shift with id {shiftId} was not found.");
            }

            var now = DateTime.UtcNow;

            if (string.IsNullOrEmpty(shift.QrToken) ||
                !shift.QrTokenExpiresAt.HasValue)
            {
                throw new BadRequestException(
                    "QR code has not been generated for this shift.");
            }

            var trimmedToken = token.Trim();

            var matchesCurrent = FixedTimeEquals(
                trimmedToken, shift.QrToken);

            var matchesPrevious =
                !string.IsNullOrEmpty(shift.PreviousQrToken) &&
                FixedTimeEquals(trimmedToken, shift.PreviousQrToken);

            if (!matchesCurrent && !matchesPrevious)
            {
                throw new BadRequestException("Invalid QR code.");
            }

            // Check current token expiration.
            if (matchesCurrent &&
                now >= shift.QrTokenExpiresAt.Value)
            {
                throw new BadRequestException(
                    "This code has expired. Scan the screen again.");
            }

            // Check previous token expiration after rotation.
            if (matchesPrevious &&
                (!shift.PreviousQrTokenExpiresAt.HasValue ||
                 now >= shift.PreviousQrTokenExpiresAt.Value))
            {
                throw new BadRequestException(
                    "This code has expired. Scan the screen again.");
            }

            EnsureWithinCheckInWindow(shift, now);

            return await CompleteCheckInAsync(
                shift,
                currentUserId,
                now,
                "You do not have an approved signup for this shift.",
                "You have already checked in to this shift.",
                cancellationToken);
        }

        public async Task<ShiftCheckInResponse> ManualCheckInAsync(
            int shiftId,
            int currentUserId,
            string currentUserRole,
            int volunteerId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var shift = await db.Shifts
                .Include(s => s.Event)
                .FirstOrDefaultAsync(
                    s => s.Id == shiftId,
                    cancellationToken);

            if (shift is null)
            {
                throw new NotFoundException(
                    $"Shift with id {shiftId} was not found.");
            }

            EnsureCanManageShift(
                shift,
                currentUserId,
                currentUserRole,
                "You do not have permission to manually check in volunteers for this shift.");

            var now = DateTime.UtcNow;
            EnsureWithinCheckInWindow(shift, now);

            return await CompleteCheckInAsync(
                shift,
                volunteerId,
                now,
                "Volunteer does not have an approved signup for this shift.",
                "Volunteer has already checked in to this shift.",
                cancellationToken);
        }

        private async Task<ShiftCheckInResponse> CompleteCheckInAsync(
             Shift shift,
             int volunteerId,
             DateTime now,
             string notApprovedMessage,
             string alreadyCheckedInMessage,
             CancellationToken cancellationToken)
        {
            // Atomic check-in: the signup row is locked/checked inside a transaction so
            // concurrent QR/manual requests cannot both credit hours. The state machine
            // remains the central status-transition authority (M73).
            var supportsTransactions = db.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory";
            var isNpgsql = db.Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL";
            await using var transaction = supportsTransactions
                ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken)
                : null;

            ShiftSignup? signup;
            try
            {
                if (isNpgsql)
                {
                    // Lock the specific signup row to prevent concurrent double check-in/credit.
                    await db.Database.ExecuteSqlInterpolatedAsync($@"
SELECT ""Id""
FROM ""ShiftSignups""
WHERE ""ShiftId"" = {shift.Id} AND ""UserId"" = {volunteerId}
FOR UPDATE;", cancellationToken);
                }

                signup = await db.ShiftSignups
                    .FirstOrDefaultAsync(
                        ss => ss.ShiftId == shift.Id &&
                              ss.UserId == volunteerId,
                        cancellationToken);

                if (signup is null)
                {
                    throw new ForbiddenException(notApprovedMessage);
                }

                // Re-check persisted state after acquiring lock/read in tx.
                if (signup.CheckInTime.HasValue ||
                    string.Equals(signup.Status, ShiftSignupStatuses.Attended, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ConflictException(alreadyCheckedInMessage);
                }

                // M73 / Section 5.1: only an Approved signup can transition to Attended.
                // Keep the same authorization/eligibility error for non-approved states
                // (including missing-approved cases surfaced as status mismatch) while
                // routing the actual transition through the central state machine.
                if (!string.Equals(
                        signup.Status,
                        ShiftSignupStatuses.Approved,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new ForbiddenException(notApprovedMessage);
                }

                ShiftSignupStateMachine.EnsureCanTransition(
                    signup.Status,
                    ShiftSignupStatuses.Attended,
                    "Only an approved sign-up that has not been checked in can be marked as attended.");

                var durationHours =
                    (decimal)(shift.EndTime - shift.StartTime).TotalHours;

                var creditedHours = Math.Round(
                    Math.Max(0m, durationHours),
                    2,
                    MidpointRounding.AwayFromZero);

                signup.Status = ShiftSignupStatuses.Attended;
                signup.CheckInTime = now;
                signup.HoursCredited = creditedHours;

                // Conditional guard at DB update level: only persist Attended+hours when the row
                // is still Approved and not checked in. This prevents a late-write double credit.
                var updated = await db.ShiftSignups
                    .Where(ss => ss.Id == signup.Id &&
                                 ss.Status == ShiftSignupStatuses.Approved &&
                                 ss.CheckInTime == null)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(ss => ss.Status, ShiftSignupStatuses.Attended)
                        .SetProperty(ss => ss.CheckInTime, now)
                        .SetProperty(ss => ss.HoursCredited, creditedHours),
                        cancellationToken);

                if (updated != 1)
                {
                    throw new ConflictException(alreadyCheckedInMessage);
                }

                // Hours are credited only after the conditional Attended transition succeeds.
                // Profile increment is in the same transaction to avoid partial crediting.
                if (creditedHours > 0)
                {
                    if (isNpgsql)
                    {
                        await db.Database.ExecuteSqlInterpolatedAsync($@"
SELECT ""Id""
FROM ""VolunteerProfiles""
WHERE ""UserId"" = {volunteerId}
FOR UPDATE;", cancellationToken);
                    }

                    var profileUpdated = await db.VolunteerProfiles
                        .Where(vp => vp.UserId == volunteerId)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(vp => vp.TotalHours, vp => vp.TotalHours + creditedHours),
                            cancellationToken);

                    // No profile row means no TotalHours field to update; hours are still recorded on signup.
                    _ = profileUpdated;
                }

                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                // Keep tracked entity consistent for the returned response.
                signup.Status = ShiftSignupStatuses.Attended;
                signup.CheckInTime = now;
                signup.HoursCredited = creditedHours;

                return new ShiftCheckInResponse(
                    shift.Id,
                    signup.Id,
                    signup.CheckInTime.Value,
                    signup.HoursCredited,
                    "Check-in recorded successfully.");
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException(alreadyCheckedInMessage);
            }
            catch (DbUpdateException ex) when (IsSerializationFailure(ex))
            {
                throw new ConflictException("Concurrent check-in conflict detected. Please retry.");
            }
        }

        private static bool IsSerializationFailure(DbUpdateException ex)
        {
            var message = ex.InnerException?.Message ?? ex.Message;
            return message.Contains("40001", StringComparison.OrdinalIgnoreCase) ||
                   message.Contains("could not serialize access", StringComparison.OrdinalIgnoreCase);
        }
        private static void EnsureCanManageShift(
            Shift shift,
            int currentUserId,
            string currentUserRole,
            string forbiddenMessage)
        {
            var isAdmin = string.Equals(
                currentUserRole, "Admin",
                StringComparison.OrdinalIgnoreCase);

            var isOwnerCoordinator =
                string.Equals(currentUserRole, "Coordinator",
                    StringComparison.OrdinalIgnoreCase) &&
                shift.Event is not null &&
                shift.Event.CoordinatorId == currentUserId;

            if (!isAdmin && !isOwnerCoordinator)
            {
                throw new ForbiddenException(forbiddenMessage);
            }
        }

        private static void EnsureWithinCheckInWindow(
            Shift shift,
            DateTime now)
        {
            var earliestCheckIn = shift.StartTime.AddMinutes(-30);

            if (now < earliestCheckIn)
            {
                throw new BadRequestException(
                    "Check-in is not open yet. You can check in starting 30 minutes before the shift.");
            }

            // Check-in closes when the shift ends.
            if (now > shift.EndTime)
            {
                throw new BadRequestException(
                    "Check-in is closed because this shift has already ended.");
            }
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            var bytesA = Encoding.UTF8.GetBytes(a);
            var bytesB = Encoding.UTF8.GetBytes(b);

            return bytesA.Length == bytesB.Length &&
                   CryptographicOperations.FixedTimeEquals(
                       bytesA, bytesB);
        }
    }
}