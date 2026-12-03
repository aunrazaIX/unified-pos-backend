using Microsoft.EntityFrameworkCore;
using System.Buffers.Binary;
using SkiaSharp;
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
        ct.ThrowIfCancellationRequested();
        var bytes = input.ToArray();
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null) throw PosException.Invalid("Invalid image contents.");
        var format = codec.EncodedFormat;
        if (format is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png))
            throw PosException.Invalid("Only JPEG and PNG images are supported.");
        // Skia may decode only the first frame of APNG; inspect its animation chunk explicitly.
        if (format == SKEncodedImageFormat.Png) RejectAnimatedPng(bytes);
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 ||
            info.Width > StoreMediaPolicy.MaximumDimension || info.Height > StoreMediaPolicy.MaximumDimension ||
            (long)info.Width * info.Height > StoreMediaPolicy.MaximumPixels)
            throw PosException.Invalid("Images must be at most 8192 pixels per side and 16 megapixels.");
        if (codec.FrameCount > 1) throw PosException.Invalid("Animated images are not supported.");
        using var bitmap = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw PosException.Invalid("Invalid or truncated image contents.");
        ct.ThrowIfCancellationRequested();
        // Encode only decoded pixels so uploaded metadata and trailing payloads are never served.
        using var image = SKImage.FromBitmap(bitmap);
        using var output = image.Encode(format, 90);
        if (output is null) throw PosException.Invalid("Image could not be processed.");
        if (output.Size > StoreMediaPolicy.MaximumFileBytes)
            throw PosException.Invalid("Processed image exceeds the 5 MiB storage limit.");
        ct.ThrowIfCancellationRequested();
        return new(output.ToArray(), format == SKEncodedImageFormat.Jpeg ? "image/jpeg" : "image/png",
            format == SKEncodedImageFormat.Jpeg ? ".jpg" : ".png", info.Width, info.Height,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
    }

    private static void RejectAnimatedPng(ReadOnlySpan<byte> contents)
    {
        const int signatureBytes = 8;
        const int chunkOverheadBytes = 12;
        var offset = signatureBytes;
        while (contents.Length - offset >= chunkOverheadBytes)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(contents.Slice(offset, 4));
            if (length > contents.Length - offset - chunkOverheadBytes)
                throw PosException.Invalid("Invalid or truncated image contents.");
            var type = contents.Slice(offset + 4, 4);
            if (type.SequenceEqual("acTL"u8)) throw PosException.Invalid("Animated images are not supported.");
            if (type.SequenceEqual("IEND"u8)) return;
            offset += (int)length + chunkOverheadBytes;
        }
        throw PosException.Invalid("Invalid or truncated image contents.");
    }

    public void Add(Guid imageId, byte[] contents) => context.Add(new StoreImageFile { Id = imageId, Contents = contents });
    public Task<StoreImageFile?> FindAsync(Guid imageId, CancellationToken ct) => context.Set<StoreImageFile>().SingleOrDefaultAsync(x => x.Id == imageId, ct);
    public void Remove(StoreImageFile file) => context.Remove(file);
}
