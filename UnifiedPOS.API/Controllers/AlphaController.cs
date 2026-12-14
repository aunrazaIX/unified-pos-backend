using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OrganizationDTO;

namespace UnifiedPOS.API.Controllers;

[ApiController, Authorize, Route("api/v1/alpha")]
[ProducesResponseType(typeof(ProblemDetails), 400)]
[ProducesResponseType(typeof(ProblemDetails), 401)]
[ProducesResponseType(typeof(ProblemDetails), 403)]
[ProducesResponseType(typeof(ProblemDetails), 404)]
[ProducesResponseType(typeof(ProblemDetails), 409)]
public sealed partial class AlphaController(IAlphaService service) : ControllerBase
{
    [HttpPost("organizations/{organizationId:guid}/stores/{storeId:guid}/location-images")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(43 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 43 * 1024 * 1024)]
    [ProducesResponseType(typeof(Envelope<StoreImageView[]>), 200)]
    public async Task<ResponseMessage> UploadStoreImages(Guid organizationId, Guid storeId, [FromForm] StoreImagesForm model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct)
    {
        var streams = new List<Stream>();
        try
        {
            foreach (var file in model.Files) streams.Add(file.OpenReadStream());
            return await service.UploadStoreImagesAsync(organizationId, storeId, streams.Select(x => new ImageUpload(x)).ToArray(), key, ct);
        }
        finally { foreach (var stream in streams) await stream.DisposeAsync(); }
    }
    public sealed class StoreImagesForm
    {
        [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MinLength(1), System.ComponentModel.DataAnnotations.MaxLength(8)]
        public List<IFormFile> Files { get; set; } = [];
    }
    [HttpDelete("organizations/{organizationId:guid}/stores/{storeId:guid}/location-images/{imageId:guid}")]
    public Task<ResponseMessage> DeleteStoreImage(Guid organizationId, Guid storeId, Guid imageId, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteStoreImageAsync(organizationId, storeId, imageId, key, ct);
    [HttpPut("organizations/{organizationId:guid}/stores/{storeId:guid}/google-maps")]
    [ProducesResponseType(typeof(Envelope<StoreView>), 200)]
    public Task<ResponseMessage> SaveStoreMaps(Guid organizationId, Guid storeId, StoreMapsInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveStoreMapsAsync(organizationId, storeId, model, key, ct);
    [HttpGet("stores/{storeId:guid}/location-images/{imageId:guid}")]
    [Produces("image/jpeg", "image/png")]
    [ProducesResponseType(typeof(Stream), 200)]
    public async Task<IActionResult> DownloadStoreImage(Guid storeId, Guid imageId, CancellationToken ct)
    {
        var image = await service.DownloadStoreImageAsync(storeId, imageId, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(image.Contents, image.ContentType, image.FileName);
    }

    [HttpPut("stores/{storeId:guid}/registers/{registerId:guid}/cashiers")] public Task<ResponseMessage> AssignRegisterCashiers(Guid storeId, Guid registerId, RegisterCashiersInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.AssignRegisterCashiersAsync(storeId, registerId, model, key, ct);
    [HttpGet("records/{kind}/{id:guid}")] public Task<ResponseMessage> InspectRecord(string kind, Guid id, CancellationToken ct) => service.InspectRecordAsync(kind, id, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<object>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/inspection/{kind}")] public Task<ResponseMessage> InspectLegacy(Guid organizationId, string kind, [FromQuery] Guid? id, [FromQuery] Pagination page, CancellationToken ct) => service.InspectLegacyAsync(organizationId, kind, id, page, ct);
    [HttpGet("context")] public Task<ResponseMessage> Context(CancellationToken ct) => service.ContextAsync(ct);
    [HttpPost("selected-store")] public Task<ResponseMessage> SelectStore(SelectStoreInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SelectStoreAsync(model, key, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<OrganizationView>>), 200)]
    [HttpGet("organizations")] public Task<ResponseMessage> Organizations([FromQuery] Pagination page, CancellationToken ct) => service.OrganizationsAsync(page, ct);
    [ProducesResponseType(typeof(Envelope<OrganizationView>), 200)]
    [HttpPost("organizations")] public Task<ResponseMessage> CreateOrganization(OrganizationInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveOrganizationAsync(null, model, key, ct);
    [ProducesResponseType(typeof(Envelope<OrganizationView>), 200)]
    [HttpPut("organizations/{id:guid}")] public Task<ResponseMessage> UpdateOrganization(Guid id, OrganizationInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveOrganizationAsync(id, model, key, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<StoreView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/stores")] public Task<ResponseMessage> Stores(Guid organizationId, [FromQuery] Pagination page, CancellationToken ct) => service.StoresAsync(organizationId, page, ct);
    [ProducesResponseType(typeof(Envelope<StoreView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/stores")] public Task<ResponseMessage> CreateStore(Guid organizationId, LocationRequest model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveStoreAsync(organizationId, null, model, key, ct);
    [ProducesResponseType(typeof(Envelope<StoreView>), 200)]
    [HttpPut("organizations/{organizationId:guid}/stores/{id:guid}")] public Task<ResponseMessage> UpdateStore(Guid organizationId, Guid id, LocationRequest model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveStoreAsync(organizationId, id, model, key, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<RegisterView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/stores/{storeId:guid}/registers")] public Task<ResponseMessage> Registers(Guid organizationId, Guid storeId, [FromQuery] Pagination page, CancellationToken ct) => service.RegistersAsync(organizationId, storeId, page, ct);
    [ProducesResponseType(typeof(Envelope<RegisterView>), 200)]
    [HttpPost("stores/{storeId:guid}/registers")] public Task<ResponseMessage> CreateRegister(Guid storeId, RegisterRequest model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveRegisterAsync(storeId, null, model, key, ct);
    [ProducesResponseType(typeof(Envelope<RegisterView>), 200)]
    [HttpPut("stores/{storeId:guid}/registers/{id:guid}")] public Task<ResponseMessage> UpdateRegister(Guid storeId, Guid id, RegisterRequest model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveRegisterAsync(storeId, id, model, key, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<AccountView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/accounts")] public Task<ResponseMessage> Accounts(Guid organizationId, [FromQuery] Guid? storeId, [FromQuery] Pagination page, CancellationToken ct) => service.AccountsAsync(organizationId, storeId, page, ct);
    [ProducesResponseType(typeof(Envelope<AccountView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/accounts")] public Task<ResponseMessage> CreateAccount(Guid organizationId, AccountInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CreateAccountAsync(organizationId, model, key, ct);
    [ProducesResponseType(typeof(Envelope<AccountView>), 200)]
    [HttpPut("accounts/{id:guid}/assignments")] public Task<ResponseMessage> AssignAccount(Guid id, AssignmentInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.AssignAccountAsync(id, model, key, ct);
    [HttpDelete("records/{kind}/{id:guid}")] public Task<ResponseMessage> DeleteRecord(string kind, Guid id, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteRecordAsync(kind, id, key, ct);
    [EndpointDescription("Read-only organization categories, including categories without products. Case-insensitive name substring search; ordered by uppercase name, name, then ID. PlatformAdmin explicitly targets any organization; Owner/Admin own organization; Manager requires a selected assigned active store; Cashier exactly one assigned active store in the organization. Standard alpha pagination limits apply. No Idempotency-Key required.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<CategoryView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/categories")] public Task<ResponseMessage> Categories(Guid organizationId, [FromQuery] Pagination page, CancellationToken ct) => service.CategoriesAsync(organizationId, page, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<ProductView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/products")] public Task<ResponseMessage> Products(Guid organizationId, [FromQuery] Guid? storeId, [FromQuery] string status, [FromQuery] Pagination page, CancellationToken ct) => service.ProductsAsync(organizationId, storeId, status, page, ct);
    [EndpointDescription("ProductView.reviewStatus is persisted review state: pending, approved, rejected, or not-required (never reviewed/not required). It is independent of syncStatus; review never synchronizes a product.")]
    [ProducesResponseType(typeof(Envelope<ProductView>), 200)]
    [HttpGet("products/{id:guid}")] public Task<ResponseMessage> Product(Guid id, CancellationToken ct) => service.ProductAsync(id, ct);
    [ProducesResponseType(typeof(Envelope<ProductView>), 200)]
    [HttpGet("registers/{registerId:guid}/lookup/{code}")] public Task<ResponseMessage> Lookup(Guid registerId, string code, CancellationToken ct) => service.LookupProductAsync(registerId, code, ct);
    [ProducesResponseType(typeof(Envelope<ProductView>), 200)]
    [HttpPost("products")] public Task<ResponseMessage> CreateProduct(ProductInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CreateProductAsync(model, key, ct);
    [HttpDelete("products/{id:guid}")] public Task<ResponseMessage> DeleteProduct(Guid id, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteProductAsync(id, key, ct);
    [EndpointDescription("Revision-controlled product edit. SKU and barcode are immutable. priceCents is in the organization currency's minor units; null leaves the product unpriced. Synced products keep Thrive-owned name, category and description (409 on change); price and isActive remain editable. PlatformAdmin any organization, Owner/Admin own organization, Manager only Pending products originating in the selected store.")]
    [ProducesResponseType(typeof(Envelope<ProductView>), 200)]
    [HttpPut("products/{id:guid}")] public Task<ResponseMessage> UpdateProduct(Guid id, ProductUpdateInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.UpdateProductAsync(id, model, key, ct);
    [EndpointDescription("Catalog price, store override and effective price for one product in one store. Revision 0 means no override row exists. Readable by every persona scoped to the store, including the store's cashier.")]
    [ProducesResponseType(typeof(Envelope<StoreProductPriceView>), 200)]
    [HttpGet("stores/{storeId:guid}/products/{productId:guid}/price")] public Task<ResponseMessage> StoreProductPrice(Guid storeId, Guid productId, CancellationToken ct) => service.StoreProductPriceAsync(storeId, productId, ct);
    [EndpointDescription("Set (priceCents) or clear (null) the store price override with expectedRevision (0 when none exists). PlatformAdmin, Owner/Admin, or Manager with this store selected.")]
    [ProducesResponseType(typeof(Envelope<StoreProductPriceView>), 200)]
    [HttpPut("stores/{storeId:guid}/products/{productId:guid}/price")] public Task<ResponseMessage> SaveStoreProductPrice(Guid storeId, Guid productId, StoreProductPriceInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveStoreProductPriceAsync(storeId, productId, model, key, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<DraftView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/drafts")] public Task<ResponseMessage> Drafts(Guid organizationId, [FromQuery] Guid? storeId, [FromQuery] Pagination page, CancellationToken ct) => service.DraftsAsync(organizationId, storeId, false, page, ct);
    [ProducesResponseType(typeof(Envelope<DataListResponse<DraftView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/completed-sales")] public Task<ResponseMessage> CompletedSales(Guid organizationId, [FromQuery] Guid? storeId, [FromQuery] Pagination page, CancellationToken ct) => service.DraftsAsync(organizationId, storeId, true, page, ct);
    [ProducesResponseType(typeof(Envelope<List<ActivityView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/activity")] public Task<ResponseMessage> Activity(Guid organizationId, [FromQuery] Guid? storeId, CancellationToken ct) => service.ActivityAsync(organizationId, storeId, ct);
    [ProducesResponseType(typeof(Envelope<DraftView>), 200)]
    [HttpGet("drafts/{id:guid}")] public Task<ResponseMessage> InspectDraft(Guid id, CancellationToken ct) => service.InspectDraftAsync(id, ct);
    [ProducesResponseType(typeof(Envelope<QuoteView>), 200)]
    [HttpPost("drafts/{id:guid}/quote")] public Task<ResponseMessage> QuoteDraft(Guid id, QuoteInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.QuoteDraftAsync(id, model, key, ct);
    [ProducesResponseType(typeof(Envelope<DraftView>), 200)]
    [HttpPut("drafts/{id:guid}")] public Task<ResponseMessage> SaveDraft(Guid id, DraftInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveDraftAsync(id, model, key, ct);
    [ProducesResponseType(typeof(Envelope<DraftView>), 200)]
    [EndpointDescription("Explicit completion. Optional tenders [{method: cash|card-external, amountCents, cashReceivedCents?}] must sum exactly to the total; the server computes changeDueCents. card-external means a standalone terminal: nothing is processed and paymentStatus becomes recorded-externally. No card data is accepted.")]
    [HttpPost("drafts/{id:guid}/complete")] public Task<ResponseMessage> CompleteDraft(Guid id, CompleteDraftInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CompleteDraftAsync(id, model, key, ct);
    [HttpDelete("drafts/{id:guid}")] public Task<ResponseMessage> DeleteDraft(Guid id, RevisionInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteDraftAsync(id, model, key, ct);
}
