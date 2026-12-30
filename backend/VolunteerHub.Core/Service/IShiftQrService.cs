using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.DTOs;

namespace VolunteerHub.Core.Service
{
    public interface IShiftQrService
    {
        Task<byte[]> GetShiftQrAsync(
            int shiftId,
            CancellationToken cancellationToken = default);
        Task<ShiftCheckInResponse> CheckInAsync(
            int shiftId,
            int currentUserId,
            string token,
            CancellationToken cancellationToken = default);

        Task<ShiftCheckInResponse> ManualCheckInAsync(
            int shiftId,
            int currentUserId,
            string currentUserRole,
            int volunteerId,
            CancellationToken cancellationToken = default);
    }
}
