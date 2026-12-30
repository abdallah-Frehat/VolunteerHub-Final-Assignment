using System;
using System.Collections.Generic;
using System.Text;

namespace VolunteerHub.Core.Service
{
    public interface IQrCodeService
    {
        byte[] GeneratePng(string payload, int pixelsPerModule = 10);
    }
}
