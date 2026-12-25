using QRCoder;

namespace TaskFlow.UI.Services;

/// <summary>Generates QR images locally with QRCoder; no online service or secret-bearing URL is used.</summary>
public sealed class QrCodeService
{
    public string ToPngDataUri(string content, int pixelsPerModule = 6)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }
}
