using SkiaSharp;

namespace ImageServer;

public sealed record ImageProcessingOptions(
    int MaxEdgePx = 1600,
    int MinLongEdgePx = 800,
    int MinShortEdgePx = 480,
    int Quality = 82,
    long MaxPixels = 40_000_000);

public sealed record ProcessedImage(byte[] Bytes, int Width, int Height, string Extension);

public sealed class ImageRejectedException(string message) : Exception(message);

/// <summary>
/// Turns whatever a manager uploads into a consistent, web-friendly picture: the content is checked to really be an
/// image (not just named like one), phone rotation is applied, metadata such as GPS location is dropped, the longest
/// edge is capped, and the result is re-encoded. Nothing is cropped and nothing is enlarged.
/// </summary>
public static class ImageProcessor
{
    public static ProcessedImage Process(Stream input, ImageProcessingOptions options, bool keepOriginalFormat = false)
    {
        using var data = SKData.Create(input);
        using var codec = SKCodec.Create(data)
            ?? throw new ImageRejectedException("The file is not a valid image.");

        var format = codec.EncodedFormat;
        if (format is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
            throw new ImageRejectedException("Only JPEG, PNG and WebP images are accepted.");

        var info = codec.Info;
        if ((long)info.Width * info.Height > options.MaxPixels)
            throw new ImageRejectedException("The image is too large to process. Please upload a smaller photo.");

        using var decoded = SKBitmap.Decode(codec)
            ?? throw new ImageRejectedException("The image could not be read.");
        using var upright = ApplyOrigin(decoded, codec.EncodedOrigin);

        var longEdge = Math.Max(upright.Width, upright.Height);
        var shortEdge = Math.Min(upright.Width, upright.Height);
        if (!keepOriginalFormat && (longEdge < options.MinLongEdgePx || shortEdge < options.MinShortEdgePx))
            throw new ImageRejectedException(
                $"The image is too small ({upright.Width}x{upright.Height}). Please upload a photo of at least {options.MinLongEdgePx}x{options.MinShortEdgePx} pixels.");

        var scale = longEdge > options.MaxEdgePx ? (double)options.MaxEdgePx / longEdge : 1d;
        var width = Math.Max(1, (int)Math.Round(upright.Width * scale));
        var height = Math.Max(1, (int)Math.Round(upright.Height * scale));

        using var sized = scale < 1d
            ? upright.Resize(new SKImageInfo(width, height, upright.ColorType, upright.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell))
                ?? throw new ImageRejectedException("The image could not be resized.")
            : upright.Copy();

        var outputFormat = keepOriginalFormat ? format : SKEncodedImageFormat.Webp;
        using var image = SKImage.FromBitmap(sized);
        using var encoded = image.Encode(outputFormat, options.Quality)
            ?? throw new ImageRejectedException("The image could not be saved.");

        var extension = outputFormat switch
        {
            SKEncodedImageFormat.Jpeg => ".jpg",
            SKEncodedImageFormat.Png => ".png",
            _ => ".webp"
        };
        return new ProcessedImage(encoded.ToArray(), width, height, extension);
    }

    /// <summary>True when a stored file would change: it is rotated by metadata or longer than the size cap.</summary>
    public static bool NeedsNormalising(Stream input, ImageProcessingOptions options)
    {
        using var data = SKData.Create(input);
        using var codec = SKCodec.Create(data);
        if (codec is null) return false;
        var rotated = codec.EncodedOrigin != SKEncodedOrigin.TopLeft;
        return rotated || Math.Max(codec.Info.Width, codec.Info.Height) > options.MaxEdgePx;
    }

    private static SKBitmap ApplyOrigin(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default) return bitmap.Copy();

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var rotated = new SKBitmap(swap ? bitmap.Height : bitmap.Width, swap ? bitmap.Width : bitmap.Height, bitmap.ColorType, bitmap.AlphaType);
        using var canvas = new SKCanvas(rotated);

        var w = bitmap.Width;
        var h = bitmap.Height;
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Translate(w, 0); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.Translate(w, h); canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Translate(0, h); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.Scale(-1, 1); canvas.RotateDegrees(-90); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(h, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.Translate(h, w); canvas.Scale(-1, 1); canvas.RotateDegrees(-90); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, w); canvas.RotateDegrees(-90); break;
        }

        canvas.DrawBitmap(bitmap, 0, 0);
        return rotated;
    }
}
