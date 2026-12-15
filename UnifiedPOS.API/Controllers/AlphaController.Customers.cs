using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("Read-only duplicate check using the exact and similar-name rules product creation enforces. Same personas as the customer directory. Exact matches block creation (409); similar IDs go in confirmedSimilarIds.")]
    [ProducesResponseType(typeof(Envelope<DuplicateCheckView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/products/duplicates")] public Task<ResponseMessage> ProductDuplicates(Guid organizationId, [FromQuery] DuplicateQuery query, CancellationToken ct) => service.ProductDuplicatesAsync(organizationId, query, ct);

    [EndpointDescription("Organization customers, paginated; searchString matches name or phone. PlatformAdmin any organization; Owner/Admin; selected-store Manager; Cashier with an assigned register. Deleted customers are hidden.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<CustomerView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/customers")] public Task<ResponseMessage> Customers(Guid organizationId, [FromQuery] Pagination page, CancellationToken ct) => service.CustomersAsync(organizationId, page, ct);

    [EndpointDescription("Create a customer in the route organization. PlatformAdmin any existing organization (404 if missing); Owner/Admin own organization; selected-store Manager; Cashier with an assigned register. Phone is unique per organization.")]
    [ProducesResponseType(typeof(Envelope<CustomerView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/customers")] public Task<ResponseMessage> CreateCustomer(Guid organizationId, CustomerInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CreateCustomerAsync(organizationId, model, key, ct);

    [ProducesResponseType(typeof(Envelope<CustomerView>), 200)]
    [HttpGet("customers/{id:guid}")] public Task<ResponseMessage> Customer(Guid id, CancellationToken ct) => service.CustomerAsync(id, ct);

    [EndpointDescription("Replace customer details with expectedRevision. PlatformAdmin (the customer's organization), Owner/Admin or selected-store Manager.")]
    [ProducesResponseType(typeof(Envelope<CustomerView>), 200)]
    [HttpPut("customers/{id:guid}")] public Task<ResponseMessage> UpdateCustomer(Guid id, CustomerUpdateInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.UpdateCustomerAsync(id, model, key, ct);

    [EndpointDescription("Soft delete with expectedRevision. Completed sales keep their customer snapshot. Owner/Admin or selected-store Manager; PlatformAdmin 403.")]
    [HttpDelete("customers/{id:guid}")] public Task<ResponseMessage> DeleteCustomer(Guid id, RevisionInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteCustomerAsync(id, model, key, ct);
}
