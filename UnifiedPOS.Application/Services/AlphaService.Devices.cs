using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public static readonly TimeSpan RegisterOnlineWindow = TimeSpan.FromMinutes(2);
    // Heartbeats inside this interval are acknowledged without a write, bounding database load from polling tills.
    private static readonly TimeSpan HeartbeatWriteInterval = TimeSpan.FromSeconds(15);

    // Heartbeats are naturally idempotent, so they skip the Idempotency-Key ledger instead of storing one row per beat.
    public async Task<ResponseMessage> HeartbeatAsync(Guid registerId, CancellationToken ct) => ResponseMessage.Ok(await uow.ExecuteAsync(async () =>
    {
        var (register, _, _) = await CashierRegisterAsync(registerId, ct);
        var now = DateTime.UtcNow;
        if (register.LastSeenAt is not DateTime seen || now - seen >= HeartbeatWriteInterval)
        {
            register.LastSeenAt = now;
            await RecordOnlineIntervalAsync(register, now, ct);
        }
        return new HeartbeatView(register.Id, register.LastSeenAt!.Value, true);
    }, ct));

    // Extends the register's current interval, or starts a new one after a gap longer than the online window.
    private async Task RecordOnlineIntervalAsync(Register register, DateTime now, CancellationToken ct)
    {
        var since = now - RegisterOnlineWindow;
        var current = (await Repository.TrackedListAsync<RegisterOnlineInterval>(x => x.RegisterId == register.Id && x.LastSeenOn >= since, ct)).MaxBy(x => x.LastSeenOn);
        if (current != null) { current.LastSeenOn = now; return; }
        Repository.Add(new RegisterOnlineInterval { RegisterId = register.Id, StoreId = register.LocationId, StartedOn = now, LastSeenOn = now });
    }

    public Task<ResponseMessage> SaveRegisterDevicesAsync(Guid storeId, Guid registerId, RegisterDevicesInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Register.Devices", key, new { storeId, registerId, model }, async () =>
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        await StoreScopeAsync(store.OrganizationId, storeId, true, ct);
        var register = await Repository.FindAsync<Register>(x => x.Id == registerId && x.LocationId == storeId, ct) ?? throw PosException.Missing();
        string Label(string? value) => (value ?? "").Trim() is { Length: <= 100 } text ? text : throw PosException.Invalid("Device labels must be at most 100 characters.");
        register.ReceiptPrinter = Label(model.ReceiptPrinter);
        register.Scanner = Label(model.Scanner);
        register.CardTerminalLabel = Label(model.CardTerminalLabel);
        AuditOrganization(store.OrganizationId, "Alpha.Register.DevicesSaved", registerId, storeId);
        return MapRegister(register);
    }, ct);

    private static RegisterView MapRegister(Register x) => new(x.Id, x.LocationId, x.Name, x.IsActive, x.LastSeenAt,
        x.LastSeenAt >= DateTime.UtcNow - RegisterOnlineWindow, x.ReceiptPrinter, x.Scanner, x.CardTerminalLabel);
}
