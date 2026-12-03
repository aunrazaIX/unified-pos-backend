using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SkiaSharp;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OrganizationDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static async Task AssertDownloadStatus(int status, Func<Task<ImageDownload>> action) => Assert.Equal(status, (await Assert.ThrowsAsync<PosException>(action)).StatusCode);

    private static byte[] Png()
    {
        return EncodedImage(2, 3, SKEncodedImageFormat.Png);
    }
    private static byte[] EncodedImage(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Transparent);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }
    private static ImageUpload Upload(byte[]? bytes = null) => new(new MemoryStream(bytes ?? Png()));

    [Theory]
    [InlineData("https://www.google.com/maps?q=Karachi")]
    [InlineData("https://google.com/maps/place/Karachi")]
    [InlineData("https://maps.google.com/?q=Karachi")]
    [InlineData("https://maps.app.goo.gl/AbC123")]
    [InlineData("https://goo.gl/maps/AbC123")]
    public void GoogleMapsAllowlistAcceptsSupportedLinks(string url) => Assert.Equal(url, StoreMediaPolicy.ValidateMapsUrl(url));

    [Theory]
    [InlineData("http://google.com/maps")]
    [InlineData("https://google.com.evil.example/maps")]
    [InlineData("https://evil.example/google.com/maps")]
    [InlineData("https://google.com/search?q=maps")]
    [InlineData("https://goo.gl/AbC123")]
    [InlineData("https://google.com:444/maps")]
    [InlineData("https://user@google.com/maps")]
    [InlineData("https://maps.app.goo.gl/")]
    [InlineData("https://127.0.0.1/maps")]
    [InlineData("https://google.com/maps#fragment")]
    public void GoogleMapsRejectsUntrustedLinks(string url) => Assert.Equal(400, Assert.Throws<PosException>(() => StoreMediaPolicy.ValidateMapsUrl(url)).StatusCode);

    [Fact]
    public async Task StoreMapsCreateUpdateClearAndInvalidUpdatePreserveExistingData()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        var input = new LocationRequest { Name = "With maps", Address = "Road", IsActive = true, GoogleMapsUrl = "https://maps.app.goo.gl/AbC123" };
        var store = Assert.IsType<StoreView>((await service.SaveStoreAsync(f.Actor.OrganizationId, null, input, Key(), default)).data);
        Assert.Equal(input.GoogleMapsUrl, store.GoogleMapsUrl); Assert.Empty(store.LocationImages!);
        input.GoogleMapsUrl = null;
        store = Assert.IsType<StoreView>((await service.SaveStoreAsync(f.Actor.OrganizationId, store.Id, input, Key(), default)).data);
        Assert.NotNull(store.GoogleMapsUrl);
        await AssertStatus(400, () => service.SaveStoreMapsAsync(f.Actor.OrganizationId, store.Id, new() { GoogleMapsUrl = "https://evil.example" }, Key(), default));
        f.Context.ChangeTracker.Clear(); Assert.NotNull((await f.Context.Set<Location>().SingleAsync(x => x.Id == store.Id)).GoogleMapsUrl);
        await service.SaveStoreMapsAsync(f.Actor.OrganizationId, store.Id, new() { GoogleMapsUrl = null }, Key(), default);
        f.Context.ChangeTracker.Clear(); Assert.Null((await f.Context.Set<Location>().SingleAsync(x => x.Id == store.Id)).GoogleMapsUrl);
    }

    [Fact]
    public async Task StoreImagesPersistMetadataAndFilesRetryDeleteAndExposeScopedReads()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        var key = Key(); var bytes = Png();
        var images = Assert.IsType<StoreImageView[]>((await service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload(bytes), Upload(bytes)], key, default)).data);
        Assert.Equal(new[] { 0, 1 }, images.Select(x => x.DisplayOrder)); Assert.Equal(2, images.Select(x => x.Id).Distinct().Count());
        await service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload(bytes), Upload(bytes)], key, default);
        Assert.Equal(2, await f.Context.Set<StoreImageFile>().CountAsync());
        await AssertStatus(409, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload(bytes)], key, default));
        var read = await f.Service.DownloadStoreImageAsync(f.Store.Id, images[0].Id, default);
        Assert.Equal("image/png", read.ContentType); Assert.DoesNotContain("/", read.FileName);
        Assert.Equal(images[0].SizeBytes, read.Contents.LongLength);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true); var platformService = f.For(platform.User, platform.Session);
        var store = Assert.IsType<StoreView>((await platformService.InspectRecordAsync("store", f.Store.Id, default)).data);
        Assert.Equal(2, store.LocationImages!.Length);
        var page = Assert.IsType<DataListResponse<StoreView>>((await platformService.StoresAsync(f.Actor.OrganizationId, new(), default)).data);
        Assert.Equal(2, Assert.Single(page.Items).LocationImages!.Length);
        await platformService.DownloadStoreImageAsync(f.Store.Id, images[0].Id, default);
        var deleteKey = Key();
        await service.DeleteStoreImageAsync(f.Actor.OrganizationId, f.Store.Id, images[0].Id, deleteKey, default);
        await service.DeleteStoreImageAsync(f.Actor.OrganizationId, f.Store.Id, images[0].Id, deleteKey, default);
        await service.DeleteStoreImageAsync(f.Actor.OrganizationId, f.Store.Id, images[0].Id, Key(), default);
        Assert.Single(await f.Context.Set<StoreImageFile>().ToListAsync());
        Assert.Equal(images[1].Id, (await f.Context.Set<StoreLocationImage>().SingleAsync()).Id);
        Assert.Equal(1, (await f.Context.Set<StoreLocationImage>().SingleAsync()).DisplayOrder);
        await AssertDownloadStatus(404, () => service.DownloadStoreImageAsync(f.Store.Id, images[0].Id, default));
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Cashier)]
    public async Task StoreMediaOnlyOwnOrganizationAdminCanMutate(UserRole role)
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(role); var service = f.For(actor.User, actor.Session);
        await AssertStatus(403, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], Key(), default));
        await AssertStatus(403, () => service.SaveStoreMapsAsync(f.Actor.OrganizationId, f.Store.Id, new(), Key(), default));
        await AssertStatus(403, () => service.DeleteStoreImageAsync(f.Actor.OrganizationId, f.Store.Id, Guid.NewGuid(), Key(), default));
        var foreign = await f.AddActor(UserRole.Admin, true); service = f.For(foreign.User, foreign.Session);
        await AssertStatus(403, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], Key(), default));
        await AssertDownloadStatus(403, () => service.DownloadStoreImageAsync(f.Store.Id, Guid.NewGuid(), default));
        Assert.Empty(await f.Context.Set<StoreImageFile>().ToListAsync());
    }

    [Fact]
    public async Task InvalidBatchAndCountOverflowLeaveExistingImagesUntouched()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        await AssertStatus(400, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload(), Upload([1, 2, 3])], Key(), default));
        await AssertStatus(400, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload([])], Key(), default));
        await AssertStatus(400, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload(new byte[StoreMediaPolicy.MaximumFileBytes + 1])], Key(), default));
        Assert.Empty(await f.Context.Set<StoreImageFile>().ToListAsync());
        await service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, Enumerable.Range(0, 8).Select(_ => Upload()).ToArray(), Key(), default);
        await AssertStatus(409, () => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], Key(), default));
        Assert.Equal(8, await f.Context.Set<StoreImageFile>().CountAsync());
        await AssertStatus(409, () => service.DeleteRecordAsync("store", f.Store.Id, Key(), default));
    }

    [Fact]
    public async Task ImageDownloadEnforcesSelectedStoreAndCurrentAssignment()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin);
        var images = Assert.IsType<StoreImageView[]>((await f.For(admin.User, admin.Session).UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], Key(), default)).data);
        var manager = await f.AddActor(UserRole.Manager); var service = f.For(manager.User, manager.Session);
        await AssertDownloadStatus(403, () => service.DownloadStoreImageAsync(f.Store.Id, images[0].Id, default));
        await service.SelectStoreAsync(new() { StoreId = f.Store.Id }, Key(), default);
        await service.DownloadStoreImageAsync(f.Store.Id, images[0].Id, default);
        f.Context.ChangeTracker.Clear(); f.Context.Remove(await f.Context.Set<UserLocation>().SingleAsync(x => x.UserId == manager.User.Id)); await f.Context.SaveChangesAsync();
        await AssertDownloadStatus(403, () => service.DownloadStoreImageAsync(f.Store.Id, images[0].Id, default));
    }

    [Fact]
    public async Task ImageDecoderRejectsUnsupportedMalformedAndOversizedImagesAndSanitizesValidImages()
    {
        using var f = await Fixture.Create();
        var storage = f.UnitOfWork.StoreImageStorage;
        using var jpeg = new MemoryStream(EncodedImage(3, 2, SKEncodedImageFormat.Jpeg));
        Assert.Equal("image/jpeg", (await storage.ValidateAsync(jpeg, default)).ContentType);
        var gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");
        await Assert.ThrowsAsync<PosException>(() => storage.ValidateAsync(new MemoryStream(gif), default));
        await Assert.ThrowsAsync<PosException>(() => storage.ValidateAsync(new MemoryStream(Png()[..24]), default));
        await Assert.ThrowsAsync<PosException>(() => storage.ValidateAsync(new MemoryStream(EncodedImage(8193, 1, SKEncodedImageFormat.Png)), default));
        var payload = Png().Concat(System.Text.Encoding.UTF8.GetBytes("<script>untrusted</script>")).ToArray();
        var clean = await storage.ValidateAsync(new MemoryStream(payload), default);
        Assert.DoesNotContain("<script>", System.Text.Encoding.UTF8.GetString(clean.Contents));
        Assert.Equal(2, clean.Width); Assert.Equal(3, clean.Height);
    }

    [Fact]
    public async Task ImageDecoderRejectsAnimatedPngAndHonorsCancellation()
    {
        using var f = await Fixture.Create();
        var storage = f.UnitOfWork.StoreImageStorage;
        var png = Png();
        // APNG control chunk: two frames and an unlimited play count.
        byte[] animation = [0, 0, 0, 8, 97, 99, 84, 76, 0, 0, 0, 2, 0, 0, 0, 0, 243, 141, 147, 112];
        var animated = png[..33].Concat(animation).Concat(png[33..]).ToArray();
        await Assert.ThrowsAsync<PosException>(() => storage.ValidateAsync(new MemoryStream(animated), default));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.ValidateAsync(new MemoryStream(png), cancellation.Token));
    }

    [Fact]
    public async Task StreamFailureCannotLeavePartialUploadOrOperation()
    {
        using var f = await Fixture.Create(); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
        var key = Key();
        await Assert.ThrowsAsync<IOException>(() => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload(), new(new FailingImageStream())], key, default));
        Assert.Empty(await f.Context.Set<StoreImageFile>().ToListAsync());
        Assert.Empty(await f.Context.Set<StoreLocationImage>().ToListAsync());
        Assert.Empty(await f.Context.Set<Operation>().ToListAsync());
        await service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], key, default);
        Assert.Single(await f.Context.Set<StoreLocationImage>().ToListAsync());
    }

    private sealed class FailingImageStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("Injected upload failure.");
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw new IOException("Injected upload failure.");
    }

    [SqlServerFact]
    public async Task StoreImageTransactionRollsBackFilesMetadataAndRetryRecordOnDatabaseFailure()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
            { InitialCatalog = "UnifiedPOS_StoreMediaTest_" + Guid.NewGuid().ToString("N") };
        var failure = new MediaSaveFailure();
        var options = new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString).AddInterceptors(failure).Options;
        await using var cleanup = new POSContext(options);
        try
        {
            using var f = await Fixture.Create(options); var admin = await f.AddActor(UserRole.Admin); var service = f.For(admin.User, admin.Session);
            var key = Key(); failure.Fail = true;
            await Assert.ThrowsAsync<IOException>(() => service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], key, default));
            f.Context.ChangeTracker.Clear();
            Assert.Empty(await f.Context.Set<StoreImageFile>().ToListAsync()); Assert.Empty(await f.Context.Set<StoreLocationImage>().ToListAsync());
            Assert.Empty(await f.Context.Set<Operation>().ToListAsync());
            failure.Fail = false;
            var images = Assert.IsType<StoreImageView[]>((await service.UploadStoreImagesAsync(f.Actor.OrganizationId, f.Store.Id, [Upload()], key, default)).data);
            failure.Fail = true;
            await Assert.ThrowsAsync<IOException>(() => service.DeleteStoreImageAsync(f.Actor.OrganizationId, f.Store.Id, images[0].Id, Key(), default));
            f.Context.ChangeTracker.Clear(); Assert.Single(await f.Context.Set<StoreImageFile>().ToListAsync()); Assert.Single(await f.Context.Set<StoreLocationImage>().ToListAsync());
        }
        finally { failure.Fail = false; await cleanup.Database.EnsureDeletedAsync(); }
    }

    private sealed class MediaSaveFailure : SaveChangesInterceptor
    {
        public bool Fail { get; set; }
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new IOException("Injected persistence failure.");
            return ValueTask.FromResult(result);
        }
    }
}
