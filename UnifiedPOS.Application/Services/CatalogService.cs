using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.CatalogDTO;

namespace UnifiedPOS.Application.Services
{
    public class CatalogService(IUnitOfWork uow, IRequestContext request) : ServiceBase(uow, request), ICatalogService
    {
        public async Task<ResponseMessage> GetReviewQueueAsync(Pagination page, CancellationToken ct, Guid? organizationId = null)
        {
            var platform = request.Role == UserRole.PlatformAdmin;
            if (!platform) RequireManager();
            var targetOrganizationId = organizationId ?? (platform ? throw PosException.Invalid("organizationId is required for platform review queues.") : OrgId);
            if (!platform && targetOrganizationId != OrgId) throw PosException.Forbidden();
            if (!await uow.AlphaRepository.AnyAsync<Organization>(x => x.Id == targetOrganizationId, ct)) throw PosException.Missing();
            var user = await uow.UserRepository.FindUserAsync(x => x.Id == ActorId && x.OrganizationId == OrgId && x.IsActive && x.Role == request.Role, ct) ?? throw PosException.Forbidden();
            var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false)
                ?? throw new PosException(401, "Session expired or revoked.");
            var locations = user.Locations.Select(x => x.LocationId).ToArray();
            if (request.Role == UnifiedPOS.Domain.Enums.UserRole.Manager)
            {
                if (session.SelectedStoreId is not Guid selected) throw PosException.Forbidden();
                if (!(await LocationAsync(selected, ct)).IsActive) throw PosException.Forbidden();
                locations = [selected];
            }
            var all = platform || request.Role is UserRole.Owner or UserRole.Admin;
            return ResponseMessage.Ok(await uow.CatalogRepository.PageProductsAsync(x => x.OrganizationId == targetOrganizationId && x.PendingReview && (all || (x.SubmittedAtLocationId.HasValue && locations.Contains(x.SubmittedAtLocationId.Value))),
                x => new ReviewQueueItem(x.Id, x.Name, x.Sku, x.Barcode, x.Price, x.CategoryId, x.SubmittedAtLocationId, x.CreatedOn), page, ct));
        }
        public Task<ResponseMessage> ReviewProductAsync(Guid id, ReviewRequest model, string key, CancellationToken ct) => MutateAsync(request.Role == UserRole.PlatformAdmin ? "Alpha.Product.Review" : "Product.Review", key, new { id, model }, async () =>
        {
            var platform = request.Role == UserRole.PlatformAdmin;
            if (!platform) RequireManager();
            if (string.IsNullOrWhiteSpace(model.Reason)) throw PosException.Invalid("Review reason is required.");
            var product = platform
                ? await uow.CatalogRepository.FindProductAsync(x => x.Id == id, ct) ?? throw PosException.Missing()
                : await ProductAsync(id, ct);
            if (!product.PendingReview) throw PosException.Conflict("Product is not pending review.");
            if (product.SubmittedAtLocationId.HasValue)
            {
                if (!await uow.AlphaRepository.AnyAsync<Location>(x => x.Id == product.SubmittedAtLocationId && x.OrganizationId == product.OrganizationId, ct))
                    throw PosException.Invalid("Product origin does not belong to its organization.");
                if (!platform && !(await LocationAsync(product.SubmittedAtLocationId.Value, ct)).IsActive && request.Role == UserRole.Manager) throw PosException.Forbidden();
            }
            product.PendingReview = false; product.IsActive = model.Approved;
            product.ReviewedBy = ActorId; product.ReviewedOn = DateTime.UtcNow; product.ReviewReason = model.Reason.Trim();
            uow.AuditRepository.AddAuditEvent(new AuditEvent { OrganizationId = product.OrganizationId, LocationId = product.SubmittedAtLocationId,
                ActorId = ActorId, Action = model.Approved ? "Product.Approved" : "Product.Rejected", EntityId = id, Reason = model.Reason.Trim() });
            return Map(product);
        }, ct);
        public Task<ResponseMessage> AddCategoryAsync(CategoryRequest model, string key, CancellationToken ct) => MutateAsync("Category.Create", key, model, () =>
        {
            RequireManager();
            var category = new Category { OrganizationId = OrgId, Name = model.Name.Trim() };
            uow.CatalogRepository.AddCategory(category); Audit("Category.Created", category.Id);
            return Task.FromResult<object?>(new { category.Id, category.Name });
        }, ct);
        public async Task<ResponseMessage> GetCategoriesAsync(Pagination page, CancellationToken ct) => ResponseMessage.Ok(await uow.CatalogRepository.PageCategoriesAsync(x => x.OrganizationId == OrgId,
            x => new { x.Id, x.Name }, page, ct));
        public async Task<ResponseMessage> GetProductsAsync(Pagination page, CancellationToken ct) => ResponseMessage.Ok(await uow.CatalogRepository.PageProductsAsync(x => x.OrganizationId == OrgId && x.MergedIntoId == null &&
            (page.SearchString == null || x.Name.Contains(page.SearchString) || x.Sku.Contains(page.SearchString) || x.Barcode == page.SearchString),
            x => new ProductResponse(x.Id, x.CategoryId, x.ParentProductId, x.Name, x.Sku, x.Barcode, x.Price, x.MinimumAge, x.IsTaxable, x.IsActive, x.MergedIntoId), page, ct));
        public async Task<ResponseMessage> LookupAsync(string code, CancellationToken ct)
        {
            code = code.Trim().ToUpperInvariant();
            var matches = await uow.CatalogRepository.PageProductsAsync(x => x.OrganizationId == OrgId && (x.Sku == code || x.Barcode == code), x => x.Id, new Pagination { PageSize = 2 }, ct);
            if (matches.TotalCount > 1) throw PosException.Conflict("Barcode and SKU resolve to different products; review the catalog codes.");
            if (matches.TotalCount == 0) throw PosException.Missing();
            var product = await uow.CatalogRepository.FindProductAsync(x => x.Id == matches.Items[0], ct, false) ?? throw PosException.Missing();
            if (product.MergedIntoId.HasValue) product = await uow.CatalogRepository.FindProductAsync(x => x.Id == product.MergedIntoId && x.OrganizationId == OrgId, ct, false) ?? throw PosException.Missing();
            return ResponseMessage.Ok(Map(product));
        }
        public Task<ResponseMessage> SaveProductAsync(Guid? id, ProductRequest model, string key, CancellationToken ct) => MutateAsync("Product.Save", key, new { id, model }, async () =>
        {
            if (request.Role is not (UnifiedPOS.Domain.Enums.UserRole.Manager or UnifiedPOS.Domain.Enums.UserRole.Cashier)) throw PosException.Forbidden();
            if (model.MinimumAge != 0) throw PosException.Invalid("Only general retail products are supported.");
            if (id.HasValue) RequireManager();
            Guid? submissionLocation = null;
            if (request.Role == UnifiedPOS.Domain.Enums.UserRole.Manager)
            {
                var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false);
                if (session?.SelectedStoreId == null) throw PosException.Forbidden();
                await LocationAsync(session!.SelectedStoreId!.Value, ct);
                submissionLocation = session.SelectedStoreId;
            }
            if (!IsManager)
            {
                if (!request.RegisterId.HasValue) throw PosException.Forbidden();
                var register = await RegisterAsync(request.RegisterId.Value, ct);
                var location = await LocationAsync(register.LocationId, ct);
                if (!location.IsActive || string.IsNullOrWhiteSpace(model.Barcode)) throw PosException.Invalid("An active store and barcode are required.");
                submissionLocation = location.Id;
            }
            Money.Validate(model.Price);
            if (!await uow.CatalogRepository.AnyCategoriesAsync(x => x.Id == model.CategoryId && x.OrganizationId == OrgId, ct)) throw PosException.Invalid("Unknown category.");
            if (model.ParentProductId.HasValue && (!await uow.CatalogRepository.AnyProductsAsync(x => x.Id == model.ParentProductId && x.OrganizationId == OrgId && x.ParentProductId == null && x.MergedIntoId == null, ct) || model.ParentProductId == id)) throw PosException.Invalid("Invalid variant parent.");
            var sku = model.Sku.Trim().ToUpperInvariant();
            var barcode = string.IsNullOrWhiteSpace(model.Barcode) ? null : model.Barcode.Trim().ToUpperInvariant();
            if (await uow.CatalogRepository.AnyProductsAsync(x => x.OrganizationId == OrgId && x.Id != id && (x.Sku == sku || x.Barcode == sku || (barcode != null && (x.Barcode == barcode || x.Sku == barcode))), ct)) throw PosException.Conflict("SKU or barcode already exists.");
            var name = model.Name.Trim();
            var normalizedName = AlphaService.NormalizeName(name);
            if (normalizedName.Length == 0) throw PosException.Invalid("Product name is required.");
            if (await uow.CatalogRepository.AnyProductsAsync(x => x.OrganizationId == OrgId && x.Id != id && x.NormalizedName == normalizedName, ct)) throw PosException.Conflict("A product with the same normalized name already exists.");
            if (!model.ConfirmSimilarName && await uow.CatalogRepository.AnyProductsAsync(x => x.OrganizationId == OrgId && x.Id != id && x.MergedIntoId == null && (x.Name.Contains(name) || name.Contains(x.Name)), ct)) throw PosException.Conflict("Similar product name exists. Select it or explicitly confirm creation.");
            var product = id.HasValue ? await uow.CatalogRepository.FindProductAsync(x => x.Id == id && x.OrganizationId == OrgId, ct) ?? throw PosException.Missing() : new Product { OrganizationId = OrgId };
            if (product.MergedIntoId.HasValue) throw PosException.Conflict("Merged products cannot be edited.");
            if (id.HasValue && product.SubmittedAtLocationId != submissionLocation) throw PosException.Forbidden();
            if (!id.HasValue) product.SubmittedAtLocationId = submissionLocation;
            product.NormalizedName = normalizedName;
            if (!id.HasValue && !IsManager) { product.PendingReview = true; product.SubmittedAtLocationId = submissionLocation; }
            product.Name = name; product.Sku = sku; product.Barcode = barcode; product.Price = model.Price; product.CategoryId = model.CategoryId;
            product.ParentProductId = model.ParentProductId; product.MinimumAge = model.MinimumAge; product.IsTaxable = model.IsTaxable; product.IsActive = model.IsActive;
            if (!id.HasValue) uow.CatalogRepository.AddProduct(product);
            Audit("Product.Saved", product.Id);
            return Map(product);
        }, ct);
        public async Task<ResponseMessage> GetStockAsync(Guid locationId, Guid productId, CancellationToken ct)
        {
            await LocationAsync(locationId, ct); await ProductAsync(productId, ct);
            var stock = await uow.CatalogRepository.FindStoreStockAsync(x => x.LocationId == locationId && x.ProductId == productId, ct, false);
            return ResponseMessage.Ok(new StockResponse(productId, locationId, stock?.Quantity ?? 0, stock?.IsBlocked ?? false));
        }
        public Task<ResponseMessage> AdjustStockAsync(Guid locationId, Guid productId, StockRequest model, string key, CancellationToken ct) => MutateAsync("Stock.Adjust", key, new { locationId, productId, model }, async () =>
        {
            RequireManager(); await LocationAsync(locationId, ct); var product = await ProductAsync(productId, ct);
            if (product.MergedIntoId.HasValue) throw PosException.Conflict("Adjust the merged target product.");
            if (decimal.Truncate(model.Adjustment) != model.Adjustment) throw PosException.Invalid("Stock adjustments require whole units.");
            var stock = await uow.CatalogRepository.FindStoreStockAsync(x => x.LocationId == locationId && x.ProductId == productId, ct);
            if (stock == null) { stock = new StoreStock { LocationId = locationId, ProductId = productId }; uow.CatalogRepository.AddStoreStock(stock); }
            if (stock.Quantity + model.Adjustment < 0) throw PosException.Invalid("Stock adjustment would make quantity negative.");
            stock.Quantity += model.Adjustment; stock.IsBlocked = model.IsBlocked;
            Audit("Stock.Adjusted", stock.Id, locationId, model.Reason);
            return new StockResponse(productId, locationId, stock.Quantity, stock.IsBlocked);
        }, ct);
        public Task<ResponseMessage> MergeAsync(MergeRequest model, string key, CancellationToken ct) => MutateAsync("Product.Merge", key, model, async () =>
        {
            RequireAdmin();
            if (model.SourceId == model.TargetId) throw PosException.Invalid("Source and target must differ.");
            var source = await ProductAsync(model.SourceId, ct); var target = await ProductAsync(model.TargetId, ct);
            if (source.MergedIntoId.HasValue || target.MergedIntoId.HasValue || !target.IsActive) throw PosException.Conflict("Only unmerged products and active targets are allowed.");
            if (source.MinimumAge != target.MinimumAge || source.IsTaxable != target.IsTaxable) throw PosException.Conflict("Products with different compliance or tax rules cannot be merged.");
            if (await uow.CatalogRepository.AnyProductsAsync(x => x.ParentProductId == source.Id, ct)) throw PosException.Conflict("Merge variants individually before their parent.");
            // Preserve immutable sale references. Inventory is transferred under the same transaction.
            var stocks = await uow.CatalogRepository.ListStocksAsync(x => x.ProductId == source.Id || x.ProductId == target.Id, ct, true, 10001);
            if (stocks.Count > 10000) throw PosException.Conflict("Merge requires a scheduled bulk operation for this catalog size.");
            foreach (var stock in stocks.Where(x => x.ProductId == source.Id))
            {
                var destination = stocks.SingleOrDefault(x => x.ProductId == target.Id && x.LocationId == stock.LocationId);
                if (destination == null) { destination = new StoreStock { LocationId = stock.LocationId, ProductId = target.Id }; uow.CatalogRepository.AddStoreStock(destination); }
                destination.Quantity += stock.Quantity; destination.IsBlocked |= stock.IsBlocked; stock.Quantity = 0;
            }
            var aliases = await uow.CatalogRepository.ListProductsAsync(x => x.OrganizationId == OrgId && x.MergedIntoId == source.Id, ct, true, 10001);
            if (aliases.Count > 10000) throw PosException.Conflict("Merge alias limit exceeded.");
            foreach (var alias in aliases) alias.MergedIntoId = target.Id;
            source.IsActive = false; source.MergedIntoId = target.Id;
            Audit("Product.Merged", source.Id, reason: model.Reason);
            return new { SourceId = source.Id, TargetId = target.Id };
        }, ct);
        private async Task<Product> ProductAsync(Guid id, CancellationToken ct) => await uow.CatalogRepository.FindProductAsync(x => x.Id == id && x.OrganizationId == OrgId, ct) ?? throw PosException.Missing();
        private static ProductResponse Map(Product x) => new(x.Id, x.CategoryId, x.ParentProductId, x.Name, x.Sku, x.Barcode, x.Price, x.MinimumAge, x.IsTaxable, x.IsActive, x.MergedIntoId);
    }
}
