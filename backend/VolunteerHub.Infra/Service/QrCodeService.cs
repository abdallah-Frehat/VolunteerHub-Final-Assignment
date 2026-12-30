using QRCoder;
using System;
using System.Collections.Generic;
using System.Text;
using VolunteerHub.Core.Service;

namespace VolunteerHub.Infra.Service
{
    public class QrCodeService : IQrCodeService
    {
        public byte[] GeneratePng(string payload, int pixelsPerModule = 10)
        {
            using var qrGenerator = new QRCodeGenerator();
            using var qrCodeData = qrGenerator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
            using var pngQrCode = new PngByteQRCode(qrCodeData);
            return pngQrCode.GetGraphic(pixelsPerModule);
        }

    }
}
