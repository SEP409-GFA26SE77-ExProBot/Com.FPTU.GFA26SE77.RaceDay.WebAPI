using RaceDay.Modules.Iam.Application.Abstractions;
using SkiaSharp;

namespace RaceDay.Modules.Iam.Infrastructure.Identity;

/// <summary>
/// Mở ảnh giấy tờ, xoay đúng chiều rồi vẽ lại thành JPEG để bỏ vị trí GPS và thông tin máy chụp.
/// QR được đọc trên ảnh gốc trước khi thu nhỏ, vì thu nhỏ làm mất chi tiết của mã.
/// </summary>
public sealed class IdentityImageReader : IIdentityImageReader
{
    /// <summary>Ảnh nén nhỏ nhưng bung ra rất lớn có thể làm cạn bộ nhớ của API.</summary>
    public const long MaxPixels = 25_000_000;

    /// <summary>Đủ để đọc chữ trên thẻ khi đối chiếu, tải nhanh trên mạng di động ở điểm check-in.</summary>
    public const int StoredLongEdge = 2000;
    private const int JpegQuality = 88;

    public IdentityImage? Read(byte[] file, bool readCardQr)
    {
        using var data = SKData.CreateCopy(file);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png)
            || codec.Info.Width <= 0 || codec.Info.Height <= 0
            || (long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return null;
        }

        using var source = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(source.Info, source.GetPixels()) != SKCodecResult.Success)
        {
            return null;
        }

        var card = readCardQr ? IdentityCardQrReader.Read(source) : null;
        using var image = SKImage.FromBitmap(source);
        return new IdentityImage(Redraw(image, codec.EncodedOrigin), card);
    }

    private static byte[] Redraw(SKImage image, SKEncodedOrigin origin)
    {
        var sideways = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var scale = Math.Min(1f, StoredLongEdge / (float)Math.Max(image.Width, image.Height));
        var drawnWidth = Math.Max(1, (int)MathF.Round(image.Width * scale));
        var drawnHeight = Math.Max(1, (int)MathF.Round(image.Height * scale));
        var (width, height) = sideways ? (drawnHeight, drawnWidth) : (drawnWidth, drawnHeight);

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Concat(Orientation(origin, width, height));
        canvas.DrawImage(image, new SKRect(0, 0, drawnWidth, drawnHeight), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var snapshot = surface.Snapshot();
        using var jpeg = snapshot.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
        return jpeg.ToArray();
    }

    /// <summary>Phép xoay và lật theo EXIF, tính trên kích thước ảnh sau khi xoay.</summary>
    private static SKMatrix Orientation(SKEncodedOrigin origin, int width, int height) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
        _ => SKMatrix.Identity
    };
}
