using Microsoft.EntityFrameworkCore;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Infrastructure.Storage;

public sealed class DatabaseStoreImageStorage(POSContext context) : IStoreImageStorage
{
    public async Task<ValidatedStoreImage> ValidateAsync(Stream contents, CancellationToken ct)
    {
        using var input = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await contents.ReadAsync(buffer, ct)) != 0)
        {
            if (input.Length + read > StoreMediaPolicy.MaximumFileBytes)
                throw PosException.Invalid("Each image must be at most 5 MiB.");
            await input.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        if (input.Length == 0) throw PosException.Invalid("Image files must not be empty.");
        input.Position = 0;
        try
        {
            var options = new DecoderOptions { SkipMetadata = true, MaxFrames = 2 };
            var info = await Image.IdentifyAsync(options, input, ct);
            var format = info.Metadata.DecodedImageFormat?.Name;
            if (format is not ("JPEG" or "PNG")) throw PosException.Invalid("Only JPEG and PNG images are supported.");
            if (info.Width > StoreMediaPolicy.MaximumDimension || info.Height > StoreMediaPolicy.MaximumDimension ||
                (long)info.Width * info.Height > StoreMediaPolicy.MaximumPixels)
                throw PosException.Invalid("Images must be at most 8192 pixels per side and 16 megapixels.");
            input.Position = 0;
            using var image = await Image.LoadAsync(options, input, ct);
            if (image.Frames.Count != 1) throw PosException.Invalid("Animated images are not supported.");
            // Re-encode decoded pixels: never serve untrusted trailing payloads or EXIF/GPS metadata.
            using var output = new MemoryStream();
            IImageEncoder encoder = format == "JPEG" ? new JpegEncoder { Quality = 90, SkipMetadata = true } : new PngEncoder { SkipMetadata = true };
            await image.SaveAsync(output, encoder, ct);
            if (output.Length > StoreMediaPolicy.MaximumFileBytes) throw PosException.Invalid("Processed image exceeds the 5 MiB storage limit.");
            return new(output.ToArray(), format == "JPEG" ? "image/jpeg" : "image/png", format == "JPEG" ? ".jpg" : ".png", image.Width, image.Height, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input.ToArray())));
        }
        catch (UnknownImageFormatException) { throw PosException.Invalid("Invalid image contents."); }
        catch (InvalidImageContentException) { throw PosException.Invalid("Invalid or truncated image contents."); }
    }

    public void Add(Guid imageId, byte[] contents) => context.Add(new StoreImageFile { Id = imageId, Contents = contents });
    public Task<StoreImageFile?> FindAsync(Guid imageId, CancellationToken ct) => context.Set<StoreImageFile>().SingleOrDefaultAsync(x => x.Id == imageId, ct);
    public void Remove(StoreImageFile file) => context.Remove(file);
}
