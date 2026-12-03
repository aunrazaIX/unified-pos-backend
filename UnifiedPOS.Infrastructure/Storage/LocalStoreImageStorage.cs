using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Infrastructure.Storage;

public sealed class LocalStoreImageStorage(
    POSContext context,
    IOptions<StoreImageStorageOptions> options,
    ILogger<LocalStoreImageStorage> logger) : IStoreImageStorage
{
    private readonly DatabaseStoreImageStorage validator = new(context);
    private readonly string root = Path.GetFullPath(options.Value.RootPath);
    private readonly Dictionary<string, byte[]> additions = new(StringComparer.Ordinal);
    private readonly HashSet<string> deletions = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> localReads = [];
    private readonly List<string> created = [];
    private readonly List<(string Original, string Backup)> moved = [];

    public Task<ValidatedStoreImage> ValidateAsync(Stream contents, CancellationToken ct) => validator.ValidateAsync(contents, ct);

    public void Add(Guid imageId, byte[] contents)
    {
        ReadOnlySpan<byte> pngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
        var extension = contents.AsSpan().StartsWith(pngSignature) ? ".png" : ".jpg";
        additions.Add(imageId.ToString("N") + extension, contents);
        // Empty contents marks a disk-backed file; existing rows retain their database bytes.
        context.Add(new StoreImageFile { Id = imageId });
    }

    public async Task<StoreImageFile?> FindAsync(Guid imageId, CancellationToken ct)
    {
        var record = await context.Set<StoreImageFile>().SingleOrDefaultAsync(x => x.Id == imageId, ct);
        if (record is null || record.Contents.Length != 0) return record;
        var fileName = await context.Set<StoreLocationImage>().Where(x => x.Id == imageId).Select(x => x.FileName).SingleAsync(ct);
        var path = ImagePath(fileName);
        var contents = await File.ReadAllBytesAsync(path, ct);
        localReads[imageId] = fileName;
        // Keep the tracked marker empty so a later SaveChanges never copies disk bytes into SQL.
        return new StoreImageFile { Id = imageId, Contents = contents };
    }

    public void Remove(StoreImageFile file)
    {
        if (localReads.TryGetValue(file.Id, out var fileName)) deletions.Add(fileName);
        var tracked = context.Set<StoreImageFile>().Local.SingleOrDefault(x => x.Id == file.Id);
        context.Remove(tracked ?? file);
    }

    internal async Task StageOrganizationDeletionAsync(Guid organizationId, CancellationToken ct)
    {
        var files = from image in context.Set<StoreLocationImage>()
                    join store in context.Set<Location>() on image.StoreId equals store.Id
                    join file in context.Set<StoreImageFile>() on image.Id equals file.Id
                    where store.OrganizationId == organizationId && file.Contents.Length == 0
                    select image.FileName;
        await foreach (var fileName in files.AsAsyncEnumerable().WithCancellation(ct))
        {
            ImagePath(fileName);
            deletions.Add(fileName);
        }
    }

    internal async Task PrepareAsync(CancellationToken ct)
    {
        if (additions.Count == 0 && deletions.Count == 0) return;
        Directory.CreateDirectory(root);
        // Staging is outside the virtual directory so deleted files cannot remain publicly accessible.
        var staging = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".transactions";
        Directory.CreateDirectory(staging);
        foreach (var (fileName, contents) in additions)
        {
            ct.ThrowIfCancellationRequested();
            var temporary = Path.Combine(staging, Guid.NewGuid().ToString("N"));
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    81920, FileOptions.Asynchronous))
                {
                    await stream.WriteAsync(contents, ct);
                    await stream.FlushAsync(ct);
                }
                var destination = ImagePath(fileName);
                File.Move(temporary, destination);
                created.Add(destination);
            }
            finally
            {
                DeleteStagedFile(temporary);
            }
        }
        foreach (var fileName in deletions)
        {
            ct.ThrowIfCancellationRequested();
            var original = ImagePath(fileName);
            var backup = Path.Combine(staging, fileName + "." + Guid.NewGuid().ToString("N") + ".deleted");
            File.Move(original, backup);
            moved.Add((original, backup));
        }
    }

    internal void Commit()
    {
        foreach (var (_, backup) in moved) DeleteStagedFile(backup);
        Reset();
    }

    internal void Rollback()
    {
        // Let failures propagate: an unsuccessful compensation needs operator attention.
        foreach (var (original, backup) in moved.AsEnumerable().Reverse()) File.Move(backup, original);
        foreach (var path in created) File.Delete(path);
        Reset();
    }

    private string ImagePath(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        if (extension is not (".jpg" or ".png") ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out var id) ||
            fileName != id.ToString("N") + extension)
            throw new InvalidOperationException("Invalid stored image filename.");
        return Path.Combine(root, fileName);
    }

    private void DeleteStagedFile(string path)
    {
        try { File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not remove a staged store image. File: {FileName}", Path.GetFileName(path));
        }
    }

    private void Reset()
    {
        additions.Clear();
        deletions.Clear();
        localReads.Clear();
        created.Clear();
        moved.Clear();
    }
}
