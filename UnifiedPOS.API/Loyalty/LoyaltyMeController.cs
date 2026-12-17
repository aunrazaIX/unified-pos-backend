using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.API.Loyalty.Contracts;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Services;

namespace UnifiedPOS.API.Loyalty;

/// <summary>The signed-in customer: profile, points, raffle and inbox.</summary>
[LoyaltyApi, ApiController, Produces("application/json")]
[Authorize(AuthenticationSchemes = LoyaltyCustomerAuth.Scheme)]
[Route(LoyaltyApiAttribute.RoutePrefix + "/me")]
public sealed class LoyaltyMeController(ILoyaltyCustomerService customers, ILoyaltyCatalogService catalog) : ControllerBase
{
    public const int DefaultPageSize = 20;

    [HttpGet]
    public async Task<CustomerProfileResponse> Get(CancellationToken ct) =>
        (await customers.GetAsync(User.CustomerId(), ct)).ToResponse();

    /// <summary>Names, push and location opt-ins (BR-R06) and the device push token.</summary>
    [HttpPatch]
    public async Task<CustomerProfileResponse> Update(UpdateProfileRequest request, CancellationToken ct) =>
        (await customers.UpdateProfileAsync(User.CustomerId(),
            new ProfileUpdate(request.FirstName, request.LastName, request.PushOptIn, request.LocationOptIn, request.PushToken), ct)).ToResponse();

    [HttpGet("wallet")]
    public async Task<WalletResponse> Wallet(CancellationToken ct) =>
        (await customers.GetWalletAsync(User.CustomerId(), ct)).ToResponse();

    /// <summary>Points history, newest first.</summary>
    [HttpGet("activity")]
    public async Task<ActivityPageResponse> Activity(
        [FromQuery] int page = 1, [FromQuery(Name = "page_size")] int pageSize = DefaultPageSize, CancellationToken ct = default) =>
        (await customers.GetActivityAsync(User.CustomerId(), page, pageSize, ct)).ToResponse();

    [HttpGet("raffle")]
    public async Task<RaffleOverviewResponse> Raffle(CancellationToken ct) =>
        (await customers.GetRaffleAsync(User.CustomerId(), ct)).ToResponse();

    [HttpGet("notifications")]
    public async Task<NotificationPageResponse> Notifications(
        [FromQuery] int page = 1, [FromQuery(Name = "page_size")] int pageSize = DefaultPageSize, CancellationToken ct = default) =>
        (await customers.GetNotificationsAsync(User.CustomerId(), page, pageSize, ct)).ToResponse();

    [HttpPost("notifications/{id:guid}/read")]
    public async Task<NotificationResponse> MarkRead(Guid id, CancellationToken ct) =>
        (await customers.MarkNotificationReadAsync(User.CustomerId(), id, ct)).ToResponse();

    /// <summary>
    /// The customer arrived at a store (geofence). Sends one promo push if BR-M02 allows it.
    /// </summary>
    [HttpPost("geofence-events")]
    public async Task<GeofenceEventResponse> GeofenceEvent(GeofenceEventRequest request, CancellationToken ct) =>
        (await catalog.HandleStoreEnterAsync(User.CustomerId(), request.StoreId, ct)).ToResponse();
}
