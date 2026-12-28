using ImageServer;
using SkiaSharp;
using Xunit;

namespace ImageServer.Tests;

public class ImageProcessorTests
{
    private static readonly ImageProcessingOptions Options = new();

    private static MemoryStream MakeImage(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.SteelBlue);
            using var paint = new SKPaint { Color = SKColors.OrangeRed };
            canvas.DrawRect(0, 0, width / 4f, height / 4f, paint);   // marker in the top-left corner
        }
        using var image = SKImage.FromBitmap(bitmap);
        return new MemoryStream(image.Encode(format, 90).ToArray());
    }

    private static SKBitmap Decode(byte[] bytes) => SKBitmap.Decode(bytes);

    [Fact]
    public void LargeImage_IsScaledDownToMaxEdge_KeepingAspectRatio()
    {
        var result = ImageProcessor.Process(MakeImage(4000, 3000), Options);

        Assert.Equal(1600, result.Width);
        Assert.Equal(1200, result.Height);
        Assert.Equal(".webp", result.Extension);
        using var decoded = Decode(result.Bytes);
        Assert.Equal((1600, 1200), (decoded.Width, decoded.Height));
    }

    [Fact]
    public void PortraitImage_IsCappedOnItsLongEdge()
    {
        var result = ImageProcessor.Process(MakeImage(3000, 4000), Options);

        Assert.Equal((1200, 1600), (result.Width, result.Height));
    }

    [Fact]
    public void ImageAlreadyWithinLimits_IsNotEnlarged()
    {
        var result = ImageProcessor.Process(MakeImage(1000, 700), Options);

        Assert.Equal((1000, 700), (result.Width, result.Height));
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    public void AcceptedFormats_AreAllStoredAsWebp(SKEncodedImageFormat format)
    {
        var result = ImageProcessor.Process(MakeImage(1200, 900, format), Options);

        Assert.Equal(".webp", result.Extension);
        Assert.Equal(SKEncodedImageFormat.Webp, SKCodec.Create(new MemoryStream(result.Bytes))!.EncodedFormat);
    }

    /// <summary>Adds an EXIF block saying "rotate 90 degrees clockwise to view upright" (orientation 6), as phones do.</summary>
    private static MemoryStream WithExifOrientation6(MemoryStream jpeg)
    {
        var bytes = jpeg.ToArray();
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22,
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0x00, 0x2A, 0, 0, 0, 8,
            0x00, 0x01,
            0x01, 0x12, 0x00, 0x03, 0, 0, 0, 1, 0x00, 0x06, 0x00, 0x00,
            0, 0, 0, 0
        ];
        return new MemoryStream([.. bytes[..2], .. exif, .. bytes[2..]]);
    }

    [Fact]
    public void PhoneRotation_IsAppliedSoThePictureIsUpright()
    {
        var result = ImageProcessor.Process(WithExifOrientation6(MakeImage(1200, 900)), Options);

        // Landscape pixels flagged "rotate 90 clockwise" become a portrait picture.
        Assert.Equal((900, 1200), (result.Width, result.Height));
        // The orange marker started top-left, so after a clockwise turn it sits top-right.
        using var decoded = Decode(result.Bytes);
        var topRight = decoded.GetPixel(decoded.Width - 20, 20);
        var topLeft = decoded.GetPixel(20, 20);
        Assert.True(topRight.Red > 200 && topRight.Blue < 100, $"expected orange at top-right, got {topRight}");
        Assert.True(topLeft.Blue > 120, $"expected blue at top-left, got {topLeft}");
    }

    [Fact]
    public void TooSmallImage_IsRejectedWithAClearMessage()
    {
        var ex = Assert.Throws<ImageRejectedException>(() => ImageProcessor.Process(MakeImage(300, 200), Options));

        Assert.Contains("too small", ex.Message);
    }

    [Fact]
    public void FileThatIsNotAnImage_IsRejected()
    {
        // Named .jpg by the client, but the content is a script.
        var fake = new MemoryStream("<script>alert(1)</script>"u8.ToArray());

        Assert.Throws<ImageRejectedException>(() => ImageProcessor.Process(fake, Options));
    }

    [Fact]
    public void AbsurdlyLargeImage_IsRejectedBeforeDecoding()
    {
        var tight = Options with { MaxPixels = 1_000_000 };

        var ex = Assert.Throws<ImageRejectedException>(() => ImageProcessor.Process(MakeImage(2000, 1000), tight));

        Assert.Contains("too large", ex.Message);
    }

    [Fact]
    public void KeepOriginalFormat_ForTidyingOldImages_KeepsFormatAndDoesNotRejectSmallOnes()
    {
        var result = ImageProcessor.Process(MakeImage(300, 200, SKEncodedImageFormat.Png), Options, keepOriginalFormat: true);

        Assert.Equal(".png", result.Extension);
        Assert.Equal((300, 200), (result.Width, result.Height));
    }

    [Fact]
    public void NeedsNormalising_OnlyForOversizedImages()
    {
        Assert.True(ImageProcessor.NeedsNormalising(MakeImage(3000, 2000), Options));
        Assert.False(ImageProcessor.NeedsNormalising(MakeImage(1200, 800), Options));
    }
}
