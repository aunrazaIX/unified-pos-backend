using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private static StoreImageView MapImage(StoreLocationImage x) => new(x.Id, x.DisplayOrder, x.FileName, x.ContentType, x.SizeBytes, x.Width, x.Height, x.CreatedOn,
        $"/api/v1/alpha/stores/{x.StoreId}/location-images/{x.Id}");

    private async Task<Location> StoreMediaAdminAsync(Guid organizationId, Guid storeId, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (!Platform && (!OrganizationAdmin || organizationId != OrgId)) throw PosException.Forbidden();
        return await Repository.FindAsync<Location>(x => x.Id == storeId && x.OrganizationId == organizationId, ct) ?? throw PosException.Missing();
    }

    public async Task<ResponseMessage> UploadStoreImagesAsync(Guid organizationId, Guid storeId, IReadOnlyList<ImageUpload> files, string key, CancellationToken ct)
    {
        await StoreMediaAdminAsync(organizationId, storeId, ct);
        if (!Guid.TryParse(key, out var operationId) || operationId == Guid.Empty) throw PosException.Invalid("Idempotency-Key must be a non-empty UUID.");
        if (files == null || files.Count is < 1 or > StoreMediaPolicy.MaximumImages) throw PosException.Invalid("Upload between 1 and 8 images.");
        var images = new List<ValidatedStoreImage>();
        foreach (var file in files) images.Add(await uow.StoreImageStorage.ValidateAsync(file.Contents, ct));
        return await MutateAsync("Alpha.Store.Images.Upload", key, new { organizationId, storeId, Hashes = images.Select(x => x.SourceHash).ToArray() }, async () =>
        {
            await StoreMediaAdminAsync(organizationId, storeId, ct);
            var existing = await Repository.StoreImagesAsync(storeId, ct);
            if (existing.Count + images.Count > StoreMediaPolicy.MaximumImages) throw PosException.Conflict("A store may have at most 8 location images.");
            var orders = Enumerable.Range(0, StoreMediaPolicy.MaximumImages).Except(existing.Select(x => x.DisplayOrder)).ToArray();
            var added = new List<StoreImageView>();
            for (var i = 0; i < images.Count; i++)
            {
                var image = images[i];
                var metadata = new StoreLocationImage { StoreId = storeId, DisplayOrder = orders[i], ContentType = image.ContentType,
                    SizeBytes = image.Contents.LongLength, Width = image.Width, Height = image.Height };
                metadata.FileName = metadata.Id.ToString("N") + image.Extension;
                uow.StoreImageStorage.Add(metadata.Id, image.Contents);
                Repository.Add(metadata);
                added.Add(MapImage(metadata));
            }
            AuditOrganization(organizationId, "Alpha.Store.Images.Added", storeId, storeId);
            return added.ToArray();
        }, ct);
    }

    public Task<ResponseMessage> DeleteStoreImageAsync(Guid organizationId, Guid storeId, Guid imageId, string key, CancellationToken ct) =>
        MutateAsync("Alpha.Store.Images.Delete", key, new { organizationId, storeId, imageId }, async () =>
        {
            await StoreMediaAdminAsync(organizationId, storeId, ct);
            var image = await Repository.FindAsync<StoreLocationImage>(x => x.Id == imageId && x.StoreId == storeId, ct);
            if (image == null)
            {
                if (await Repository.AnyAsync<StoreLocationImage>(x => x.Id == imageId, ct)) throw PosException.Missing();
                return null;
            }
            var file = await uow.StoreImageStorage.FindAsync(imageId, ct) ?? throw new InvalidOperationException("Store image file is missing.");
            Repository.Remove(image);
            uow.StoreImageStorage.Remove(file);
            AuditOrganization(organizationId, "Alpha.Store.Image.Deleted", imageId, storeId);
            return null;
        }, ct);

    public Task<ResponseMessage> SaveStoreMapsAsync(Guid organizationId, Guid storeId, StoreMapsInput model, string key, CancellationToken ct) =>
        MutateAsync("Alpha.Store.Maps.Save", key, new { organizationId, storeId, model }, async () =>
        {
            var store = await StoreMediaAdminAsync(organizationId, storeId, ct);
            store.GoogleMapsUrl = StoreMediaPolicy.ValidateMapsUrl(model.GoogleMapsUrl);
            if (model.Latitude.HasValue != model.Longitude.HasValue) throw PosException.Invalid("Provide both latitude and longitude, or neither.");
            if (model.Latitude is < -90 or > 90 || model.Longitude is < -180 or > 180) throw PosException.Invalid("Latitude must be -90..90 and longitude -180..180.");
            store.Latitude = model.Latitude.HasValue ? Math.Round(model.Latitude.Value, 6) : null;
            store.Longitude = model.Longitude.HasValue ? Math.Round(model.Longitude.Value, 6) : null;
            AuditOrganization(organizationId, "Alpha.Store.Maps.Saved", storeId, storeId);
            return await MapStoreAsync(store, ct);
        }, ct);

    public async Task<ImageDownload> DownloadStoreImageAsync(Guid storeId, Guid imageId, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        var image = await Repository.FindAsync<StoreLocationImage>(x => x.Id == imageId && x.StoreId == storeId, ct) ?? throw PosException.Missing();
        var file = await uow.StoreImageStorage.FindAsync(imageId, ct) ?? throw new InvalidOperationException("Store image file is missing.");
        return new(file.Contents, image.ContentType, image.FileName);
    }
}
