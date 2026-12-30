using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Service
{
    public interface IShiftNoShowService
    {
        /// <summary>
        /// Transitions an Approved signup with no check-in after shift end to NoShow
        /// without crediting any hours. Rejects non-Approved statuses with 400.
        /// </summary>
        Task TransitionSignupToNoShowAsync(
            int signupId,
            DateTime? asOfUtc = null,
            CancellationToken cancellationToken = default);
    }
}
