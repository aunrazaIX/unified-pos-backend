using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static async Task<Guid> SavedDraftAsync(Fixture f)
    {
        var id = Guid.NewGuid();
        await f.Service.SaveDraftAsync(id, f.Input(), Key(), default);
        return id;
    }

    private static CompleteDraftInput Tenders(params TenderInput[] tenders) => new() { ExpectedRevision = 1, Tenders = tenders };

    [Fact]
    public async Task SplitTenderRecordsChangeAndRecordedExternallyStatus()
    {
        using var f = await Fixture.Create();
        var id = await SavedDraftAsync(f);
        var completed = Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(id, Tenders(
            new() { Method = AlphaService.CashTender, AmountCents = 150, CashReceivedCents = 200 },
            new() { Method = AlphaService.ExternalCardTender, AmountCents = 100 }), Key(), default)).data);

        Assert.Equal((AlphaService.RecordedExternallyPaymentStatus, 50L, 150L, 100L), (completed.PaymentStatus, completed.ChangeDueCents, completed.PlannedCashCents, completed.PlannedCardCents));
        Assert.Equal([AlphaService.CashTender, AlphaService.ExternalCardTender], completed.Tenders!.Select(x => x.Method));
        Assert.Null(completed.Tenders![1].CashReceivedCents);

        var listed = Assert.IsType<DataListResponse<DraftView>>((await f.Service.DraftsAsync(f.Actor.OrganizationId, null, true, new(), default)).data);
        Assert.Equal(50L, Assert.Single(listed.Items).ChangeDueCents);
        Assert.Equal(2, Assert.Single(listed.Items).Tenders!.Length);
    }

    [Fact]
    public async Task CashWithoutReceivedAmountIsExactAndOmittedTendersKeepLegacyBehavior()
    {
        using var f = await Fixture.Create();
        var exact = Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(await SavedDraftAsync(f), Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 250 }), Key(), default)).data);
        Assert.Equal((0L, 250L), (exact.ChangeDueCents, exact.Tenders![0].CashReceivedCents!.Value));

        var legacy = Assert.IsType<DraftView>((await f.Service.CompleteDraftAsync(await SavedDraftAsync(f), new() { ExpectedRevision = 1 }, Key(), default)).data);
        Assert.Equal((AlphaService.NotProcessedPaymentStatus, 0), (legacy.PaymentStatus, legacy.Tenders!.Length));
    }

    public static TheoryData<TenderInput[]> InvalidTenders => new()
    {
        Array.Empty<TenderInput>(),
        new[] { new TenderInput { Method = AlphaService.CashTender, AmountCents = 249 } },
        new[] { new TenderInput { Method = AlphaService.CashTender, AmountCents = 300, CashReceivedCents = 300 } },
        new[] { new TenderInput { Method = AlphaService.CashTender, AmountCents = 250, CashReceivedCents = 200 } },
        new[] { new TenderInput { Method = AlphaService.ExternalCardTender, AmountCents = 250, CashReceivedCents = 250 } },
        new[] { new TenderInput { Method = "gift-card", AmountCents = 250 } },
        new[] { new TenderInput { Method = AlphaService.CashTender, AmountCents = 0 }, new TenderInput { Method = AlphaService.CashTender, AmountCents = 250 } },
        Enumerable.Range(0, 11).Select(_ => new TenderInput { Method = AlphaService.CashTender, AmountCents = 1 }).ToArray(),
    };

    [Theory]
    [MemberData(nameof(InvalidTenders))]
    public async Task InvalidTendersRejectCompletionWithoutSideEffects(TenderInput[] tenders)
    {
        using var f = await Fixture.Create();
        var id = await SavedDraftAsync(f);
        await AssertStatus(400, () => f.Service.CompleteDraftAsync(id, Tenders(tenders), Key(), default));
        f.Context.ChangeTracker.Clear();
        Assert.Null((await f.Context.Set<CheckoutDraft>().SingleAsync(x => x.Id == id)).CompletedOn);
        Assert.Empty(await f.Context.Set<CheckoutTender>().ToListAsync());
    }

    [Fact]
    public async Task RecordedTendersAreImmutableAndRetriesDoNotDuplicate()
    {
        using var f = await Fixture.Create();
        var id = await SavedDraftAsync(f);
        var input = Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 250, CashReceivedCents = 300 });
        await f.Service.CompleteDraftAsync(id, input, Key(), default);
        await f.Service.CompleteDraftAsync(id, input, Key(), default);
        f.Context.ChangeTracker.Clear();
        var tender = await f.Context.Set<CheckoutTender>().SingleAsync();

        tender.AmountCents = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
        f.Context.ChangeTracker.Clear();
        f.Context.Remove(await f.Context.Set<CheckoutTender>().SingleAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
        f.Context.ChangeTracker.Clear();
        f.Context.Add(new CheckoutTender { CheckoutDraftId = id, Sequence = 1, Method = AlphaService.CashTender, AmountCents = 1, CashReceivedCents = 1 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task PlatformCannotRecordTenders()
    {
        using var f = await Fixture.Create();
        var id = await SavedDraftAsync(f);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        await AssertStatus(403, () => f.For(platform.User, platform.Session).CompleteDraftAsync(id, Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 250 }), Key(), default));
    }
}
