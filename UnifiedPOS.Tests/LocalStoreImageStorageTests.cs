using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Infrastructure;
using UnifiedPOS.Infrastructure.Storage;
using Xunit;

namespace UnifiedPOS.Tests;

public sealed class LocalStoreImageStorageTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "UnifiedPOS.Tests", Guid.NewGuid().ToString("N"));
    private readonly POSContext context = new(new DbContextOptionsBuilder<POSContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private LocalStoreImageStorage Storage => new(context,
        Options.Create(new StoreImageStorageOptions { RootPath = Path.Combine(directory, "UploadAttachments") }),
        NullLogger<LocalStoreImageStorage>.Instance);

    private string PathFor(StoreLocationImage image) => Path.Combine(directory, "UploadAttachments", image.FileName);

    private static byte[] Png()
    {
        using var bitmap = new SKBitmap(2, 3);
        bitmap.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private StoreLocationImage Add(LocalStoreImageStorage storage, byte[] bytes, Guid? storeId = null)
    {
        var image = new StoreLocationImage { StoreId = storeId ?? Guid.NewGuid(), ContentType = "image/png", SizeBytes = bytes.Length, Width = 2, Height = 3 };
        image.FileName = image.Id.ToString("N") + ".png";
        storage.Add(image.Id, bytes);
        context.Add(image);
        return image;
    }

    private async Task CommitAsync(LocalStoreImageStorage storage)
    {
        await storage.PrepareAsync(default);
        await context.SaveChangesAsync();
        storage.Commit();
        context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task NewUploadsStoreBytesOnDiskAndKeepOnlyAnEmptyDatabaseMarker()
    {
        var storage = Storage;
        var bytes = Png();
        var image = Add(storage, bytes);
        await CommitAsync(storage);

        Assert.Equal(bytes, await File.ReadAllBytesAsync(PathFor(image)));
        Assert.Empty((await context.Set<StoreImageFile>().SingleAsync()).Contents);
        var download = await storage.FindAsync(image.Id, default);
        Assert.Equal(bytes, download!.Contents);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        Assert.Empty((await context.Set<StoreImageFile>().SingleAsync()).Contents);
    }

    [Fact]
    public async Task JpegUploadsUseJpgFilenamesAndRemainReadable()
    {
        using var bitmap = new SKBitmap(2, 3);
        bitmap.Erase(SKColors.Blue);
        using var imageData = SKImage.FromBitmap(bitmap);
        using var encoded = imageData.Encode(SKEncodedImageFormat.Jpeg, 90);
        var bytes = encoded.ToArray();
        var storage = Storage;
        var image = new StoreLocationImage { StoreId = Guid.NewGuid(), ContentType = "image/jpeg", SizeBytes = bytes.Length, Width = 2, Height = 3 };
        image.FileName = image.Id.ToString("N") + ".jpg";
        storage.Add(image.Id, bytes);
        context.Add(image);
        await CommitAsync(storage);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(PathFor(image)));
        Assert.Equal(bytes, (await storage.FindAsync(image.Id, default))!.Contents);
    }

    [Fact]
    public async Task UploadRollbackRemovesPublishedFilesAndAllowsRetry()
    {
        var storage = Storage;
        var bytes = Png();
        var image = Add(storage, bytes);
        await storage.PrepareAsync(default);
        Assert.True(File.Exists(PathFor(image)));
        storage.Rollback();
        context.ChangeTracker.Clear();
        Assert.False(File.Exists(PathFor(image)));
        Assert.Empty(await context.Set<StoreImageFile>().ToArrayAsync());

        var retry = Add(storage, bytes);
        await CommitAsync(storage);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(PathFor(retry)));
    }

    [Fact]
    public async Task DeleteRollbackRestoresFileAndCommitRemovesIt()
    {
        var storage = Storage;
        var bytes = Png();
        var image = Add(storage, bytes);
        await CommitAsync(storage);
        var file = (await storage.FindAsync(image.Id, default))!;
        storage.Remove(file);
        context.Remove(await context.Set<StoreLocationImage>().SingleAsync());
        await storage.PrepareAsync(default);
        Assert.False(File.Exists(PathFor(image)));
        storage.Rollback();
        context.ChangeTracker.Clear();
        Assert.Equal(bytes, await File.ReadAllBytesAsync(PathFor(image)));
        Assert.Single(await context.Set<StoreImageFile>().ToArrayAsync());

        storage.Remove((await storage.FindAsync(image.Id, default))!);
        context.Remove(await context.Set<StoreLocationImage>().SingleAsync());
        await CommitAsync(storage);
        Assert.False(File.Exists(PathFor(image)));
        Assert.Empty(await context.Set<StoreImageFile>().ToArrayAsync());
        Assert.Empty(Directory.GetFiles(Path.Combine(directory, "UploadAttachments.transactions")));
    }

    [Fact]
    public async Task LegacyDatabaseImagesRemainReadableAndDeletableWithoutDiskStorage()
    {
        var bytes = Png();
        var file = new StoreImageFile { Contents = bytes };
        context.Add(file);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var storage = Storage;
        var download = await storage.FindAsync(file.Id, default);
        Assert.Equal(bytes, download!.Contents);
        storage.Remove(download);
        await CommitAsync(storage);
        Assert.Empty(await context.Set<StoreImageFile>().ToArrayAsync());
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public async Task PartialBatchWriteFailureRollsBackNewFilesWithoutOverwritingExistingFiles()
    {
        var storage = Storage;
        var bytes = Png();
        var first = Add(storage, bytes);
        var second = Add(storage, bytes);
        Directory.CreateDirectory(Path.GetDirectoryName(PathFor(second))!);
        await File.WriteAllBytesAsync(PathFor(second), [1, 2, 3]);

        await Assert.ThrowsAsync<IOException>(() => storage.PrepareAsync(default));
        storage.Rollback();
        Assert.False(File.Exists(PathFor(first)));
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(PathFor(second)));
        Assert.Empty(Directory.GetFiles(Path.Combine(directory, "UploadAttachments.transactions")));
    }

    [Fact]
    public async Task CancelledWriteDoesNotPublishFiles()
    {
        var storage = Storage;
        var image = Add(storage, Png());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.PrepareAsync(cancellation.Token));
        storage.Rollback();
        Assert.False(File.Exists(PathFor(image)));
    }

    [Fact]
    public async Task StoredPathTraversalIsRejected()
    {
        var storage = Storage;
        var image = Add(storage, Png());
        image.FileName = "../outside.png";
        await context.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.FindAsync(image.Id, default));
    }

    [Fact]
    public async Task OrganizationDeletionStagesOnlyItsOwnLocalImagesAndCanRollBack()
    {
        var ownStore = new Location { OrganizationId = Guid.NewGuid() };
        var otherStore = new Location { OrganizationId = Guid.NewGuid() };
        context.AddRange(ownStore, otherStore);
        var storage = Storage;
        var own = Add(storage, Png(), ownStore.Id);
        var other = Add(storage, Png(), otherStore.Id);
        await CommitAsync(storage);

        await storage.StageOrganizationDeletionAsync(ownStore.OrganizationId, default);
        await storage.PrepareAsync(default);
        Assert.False(File.Exists(PathFor(own)));
        Assert.True(File.Exists(PathFor(other)));
        storage.Rollback();
        Assert.True(File.Exists(PathFor(own)));
        Assert.True(File.Exists(PathFor(other)));

        await storage.StageOrganizationDeletionAsync(ownStore.OrganizationId, default);
        await storage.PrepareAsync(default);
        storage.Commit();
        Assert.False(File.Exists(PathFor(own)));
        Assert.True(File.Exists(PathFor(other)));
    }

    [SqlServerFact]
    public async Task UnitOfWorkCompensatesFilesWhenSqlSaveFailsAndSupportsRetry()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
        {
            InitialCatalog = "UnifiedPOS_LocalImages_" + Guid.NewGuid().ToString("N")
        };
        var failure = new ImageSaveFailure();
        var dbOptions = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString).AddInterceptors(failure).Options;
        await using var database = new POSContext(dbOptions);
        try
        {
            await database.Database.MigrateAsync();
            var organization = new Organization { Name = "Storage tests", Currency = "PKR" };
            var store = new Location { OrganizationId = organization.Id, Name = "Store" };
            database.AddRange(organization, store);
            await database.SaveChangesAsync();
            var storage = new LocalStoreImageStorage(database,
                Options.Create(new StoreImageStorageOptions { RootPath = Path.Combine(directory, "UploadAttachments") }),
                NullLogger<LocalStoreImageStorage>.Instance);
            var unitOfWork = new UnitOfWork(database, storage);
            var bytes = Png();
            var id = Guid.NewGuid();
            var fileName = id.ToString("N") + ".png";
            Task<Guid> Upload() => unitOfWork.ExecuteAsync(() =>
            {
                storage.Add(id, bytes);
                database.Add(new StoreLocationImage { Id = id, StoreId = store.Id, FileName = fileName,
                    ContentType = "image/png", SizeBytes = bytes.Length, Width = 2, Height = 3 });
                return Task.FromResult(id);
            });

            failure.Fail = true;
            await Assert.ThrowsAsync<IOException>(Upload);
            Assert.False(File.Exists(Path.Combine(directory, "UploadAttachments", fileName)));
            database.ChangeTracker.Clear();
            Assert.Empty(await database.Set<StoreImageFile>().ToArrayAsync());
            failure.Fail = false;
            await Upload();
            Assert.True(File.Exists(Path.Combine(directory, "UploadAttachments", fileName)));

            Task<bool> Delete() => unitOfWork.ExecuteAsync(async () =>
            {
                storage.Remove((await storage.FindAsync(id, default))!);
                database.Remove(await database.Set<StoreLocationImage>().SingleAsync(x => x.Id == id));
                return true;
            });
            failure.Fail = true;
            await Assert.ThrowsAsync<IOException>(Delete);
            database.ChangeTracker.Clear();
            Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(directory, "UploadAttachments", fileName)));
            Assert.Single(await database.Set<StoreImageFile>().ToArrayAsync());
            failure.Fail = false;
            await Delete();
            Assert.False(File.Exists(Path.Combine(directory, "UploadAttachments", fileName)));
            Assert.Empty(await database.Set<StoreImageFile>().ToArrayAsync());
        }
        finally
        {
            failure.Fail = false;
            await database.Database.EnsureDeletedAsync();
        }
    }

    private sealed class ImageSaveFailure : SaveChangesInterceptor
    {
        public bool Fail { get; set; }
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new IOException("Injected image save failure.");
            return ValueTask.FromResult(result);
        }
    }

    public void Dispose()
    {
        context.Dispose();
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
