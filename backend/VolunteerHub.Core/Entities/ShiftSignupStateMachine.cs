using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Exceptions;

namespace VolunteerHub.Core.Entities
{
    public static class ShiftSignupStateMachine
    {
        private static readonly HashSet<string> TerminalStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ShiftSignupStatuses.Rejected,
        ShiftSignupStatuses.Cancelled,
        ShiftSignupStatuses.Attended,
        ShiftSignupStatuses.NoShow
    };

        private static readonly Dictionary<string, HashSet<string>> AllowedTransitions =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [ShiftSignupStatuses.Pending] = new(StringComparer.OrdinalIgnoreCase)
                {
                ShiftSignupStatuses.Approved,
                ShiftSignupStatuses.Rejected,
                ShiftSignupStatuses.Cancelled
                },
                [ShiftSignupStatuses.Approved] = new(StringComparer.OrdinalIgnoreCase)
                {
                ShiftSignupStatuses.Cancelled,
                ShiftSignupStatuses.Attended,
                ShiftSignupStatuses.NoShow
                }
            };

        public static bool IsTerminal(string? status) =>
            !string.IsNullOrWhiteSpace(status) && TerminalStatuses.Contains(status);

        public static bool CanTransition(string? currentStatus, string? targetStatus)
        {
            if (string.IsNullOrWhiteSpace(currentStatus) || string.IsNullOrWhiteSpace(targetStatus))
            {
                return false;
            }

            if (IsTerminal(currentStatus))
            {
                return false;
            }

            return AllowedTransitions.TryGetValue(currentStatus, out var allowedTargets) &&
                   allowedTargets.Contains(targetStatus);
        }

        public static void EnsureCanTransition(
            string? currentStatus,
            string targetStatus,
            string? customMessage = null)
        {
            if (CanTransition(currentStatus, targetStatus))
            {
                return;
            }

            var message = !string.IsNullOrWhiteSpace(customMessage)
                ? customMessage
                : $"Cannot transition sign-up from '{currentStatus ?? "Unknown"}' to '{targetStatus}'.";

            throw new BadRequestException(message);
        }
    }
}
