using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.API.Controllers;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.DTOs;
using UnifiedPOS.Application.Validation;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static async Task AssertDiscountStatus(int status, Func<Task<ResponseMessage>> action) =>
        Assert.Equal(status, (await Assert.ThrowsAnyAsync<PosException>(action)).StatusCode);

    private static ConfigurationInput BasicDiscount(string name = "Seasonal") => new() { Name = name, Benefit = new Percentage { BasisPoints = 1250 } };
    private static T DiscountData<T>(ResponseMessage response) => response.data is T typed ? typed : JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(response.data, JsonOptions), JsonOptions)!;

    public static TheoryData<string, string> DiscountBenefits => new()
    {
        { "{\"type\":\"percentage\",\"basisPoints\":1250}", "{\"type\":\"percentage\",\"basisPoints\":10001}" },
        { "{\"type\":\"fixed-item\",\"amountMinor\":1234}", "{\"type\":\"fixed-item\",\"amountMinor\":0}" },
        { "{\"type\":\"fixed-cart\",\"amountMinor\":1000}", "{\"type\":\"fixed-cart\",\"amountMinor\":-1}" },
        { "{\"type\":\"special-price\",\"priceMinor\":500}", "{\"type\":\"special-price\",\"priceMinor\":0}" },
        { "{\"type\":\"quantity-tier\",\"tiers\":[{\"minimumQuantity\":2,\"value\":{\"method\":\"percentage\",\"basisPoints\":500}}]}", "{\"type\":\"quantity-tier\",\"tiers\":[]}" },
        { "{\"type\":\"spend-tier\",\"tiers\":[{\"minimumSpendMinor\":2000,\"value\":{\"method\":\"amount\",\"amountMinor\":100}}]}", "{\"type\":\"spend-tier\",\"tiers\":[]}" },
        { "{\"type\":\"graduated\",\"tiers\":[{\"minimumQuantity\":2,\"value\":{\"method\":\"price\",\"amountMinor\":100}}]}", "{\"type\":\"graduated\",\"tiers\":[]}" },
        { "{\"type\":\"threshold\",\"thresholdMinor\":5000,\"basisPoints\":1000}", "{\"type\":\"threshold\",\"thresholdMinor\":0,\"basisPoints\":1000}" },
        { "{\"type\":\"bundle\",\"quantity\":3,\"priceMinor\":500}", "{\"type\":\"bundle\",\"quantity\":0,\"priceMinor\":500}" },
        { "{\"type\":\"mix-match\",\"quantity\":3,\"priceMinor\":500}", "{\"type\":\"mix-match\",\"quantity\":3,\"priceMinor\":0}" },
        { "{\"type\":\"buy-get\",\"buyQuantity\":2,\"rewardQuantity\":1}", "{\"type\":\"buy-get\",\"buyQuantity\":0,\"rewardQuantity\":1}" },
        { "{\"type\":\"second-item\",\"basisPoints\":5000}", "{\"type\":\"second-item\",\"basisPoints\":0}" },
        { "{\"type\":\"cheapest\",\"buyQuantity\":3,\"rewardQuantity\":1,\"basisPoints\":10000}", "{\"type\":\"cheapest\",\"buyQuantity\":1,\"rewardQuantity\":2,\"basisPoints\":10000}" },
        { "{\"type\":\"free-gift\",\"rewardQuantity\":1}", "{\"type\":\"free-gift\",\"rewardQuantity\":0}" },
        { "{\"type\":\"cross-category\",\"buyQuantity\":2,\"rewardQuantity\":1,\"reward\":{\"method\":\"percentage\",\"basisPoints\":1000}}", "{\"type\":\"cross-category\",\"buyQuantity\":2,\"rewardQuantity\":0}" },
        { "{\"type\":\"next-voucher\",\"value\":{\"method\":\"amount\",\"amountMinor\":100},\"validDays\":30}", "{\"type\":\"next-voucher\",\"value\":{\"method\":\"amount\",\"amountMinor\":100},\"validDays\":0}" },
        { "{\"type\":\"shipping\"}", "{\"type\":\"shipping\",\"value\":{\"method\":\"price\",\"amountMinor\":100}}" },
        { "{\"type\":\"cashback\",\"value\":{\"method\":\"percentage\",\"basisPoints\":1000}}", "{\"type\":\"cashback\",\"value\":{\"method\":\"amount\",\"amountMinor\":100},\"delayDays\":-1}" },
        { "{\"type\":\"loyalty\",\"points\":100,\"amountMinor\":1000}", "{\"type\":\"loyalty\",\"points\":0,\"amountMinor\":1000}" },
        { "{\"type\":\"subscription\",\"basisPoints\":1000,\"cycles\":3}", "{\"type\":\"subscription\",\"basisPoints\":1000,\"cycles\":0}" }
    };

    [Theory, MemberData(nameof(DiscountBenefits))]
    public async Task EveryDiscountTypeSerializesValidatesPersistsAndStaysInertUntilActive(string validJson, string invalidJson)
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        var service = f.For(platform.User, platform.Session);
        ConfigurationInput Parse(string json) => JsonSerializer.Deserialize<ConfigurationInput>("{\"name\":\"Offer\",\"benefit\":" + json + "}", JsonOptions)!;
        var input = Parse(validJson);
        var response = DiscountData<DiscountView>(await service.SaveDiscountAsync(f.Actor.OrganizationId, null, input, 0, Key(), default));
        Assert.Equal(input.Benefit.GetType(), response.Configuration.Benefit.GetType());
        Assert.Equal("draft", response.State); Assert.False(response.Readiness.Executable);
        Assert.Contains("not-active", response.Readiness.Blockers);
        var detail = DiscountData<DiscountView>(await service.DiscountAsync(f.Actor.OrganizationId, response.Id, default));
        Assert.Equal(response.Configuration.Benefit.GetType(), detail.Configuration.Benefit.GetType());
        var encoded = JsonSerializer.Serialize<Benefit>(detail.Configuration.Benefit, JsonOptions);
        Assert.Equal(JsonDocument.Parse(validJson).RootElement.GetProperty("type").GetString(), JsonDocument.Parse(encoded).RootElement.GetProperty("type").GetString());
        var error = await Assert.ThrowsAsync<FieldValidationException>(() => service.SaveDiscountAsync(f.Actor.OrganizationId, null, Parse(invalidJson), 0, Key(), default));
        Assert.Contains(error.Errors.Keys, key => key.StartsWith("benefit"));
        Assert.Single(await f.Context.Set<DiscountConfiguration>().ToArrayAsync());
    }

    [Theory]
    [InlineData(UserRole.Owner)] [InlineData(UserRole.Admin)] [InlineData(UserRole.Manager)] [InlineData(UserRole.Cashier)]
    public async Task DiscountManagementDeniesEveryTenantPersona(UserRole role)
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(role); var service = f.For(actor.User, actor.Session); var org = actor.User.OrganizationId;
        // Tenant administrators and managers may read the summary directory; everything else stays platform-only.
        if (role == UserRole.Cashier) await AssertDiscountStatus(403, () => service.DiscountsAsync(org, new(), default));
        await AssertDiscountStatus(403, () => service.DiscountAsync(org, Guid.NewGuid(), default));
        await AssertDiscountStatus(403, () => service.SaveDiscountAsync(org, null, BasicDiscount(), 0, Key(), default));
        await AssertDiscountStatus(403, () => service.DiscountLifecycleAsync(org, Guid.NewGuid(), new() { ExpectedRevision = 1, State = "configured" }, Key(), default));
        await AssertDiscountStatus(403, () => service.DiscountHistoryAsync(org, Guid.NewGuid(), new(), default));
        await AssertDiscountStatus(403, () => service.DiscountPolicyAsync(org, default));
        await AssertDiscountStatus(403, () => service.SaveDiscountPolicyAsync(org, new() { ProductIds = [] }, Key(), default));
        await AssertDiscountStatus(403, () => service.DiscountPolicyHistoryAsync(org, new(), default));
    }

    [Fact]
    public void DiscountHttpActionsHavePlatformOnlyAuthorization()
    {
        Assert.Equal("PlatformAdmin,Owner,Admin,Manager", typeof(AlphaController).GetMethod("Discounts")!.GetCustomAttribute<AuthorizeAttribute>()!.Roles);
        var actions = new[] { "Discount", "CreateDiscount", "UpdateDiscount", "DiscountLifecycle", "DiscountVersions", "DiscountExclusions", "SaveDiscountExclusions", "DiscountExclusionVersions" };
        foreach (var action in actions) Assert.Equal("PlatformAdmin", typeof(AlphaController).GetMethod(action)!.GetCustomAttribute<AuthorizeAttribute>()!.Roles);
    }

    [Fact]
    public async Task MinimalDiscountHasUnrestrictedDefaultsAndExplicitOrganizationScope()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        var result = DiscountData<DiscountView>(await service.SaveDiscountAsync(f.Actor.OrganizationId, null, BasicDiscount("  Summer  "), 0, Key(), default));
        Assert.Equal(f.Actor.OrganizationId, result.OrganizationId); Assert.NotEqual(platform.User.OrganizationId, result.OrganizationId);
        Assert.Equal(1, result.Revision); Assert.True(result.Readiness.ConfigurationReady); Assert.False(result.Readiness.Executable);
        var config = result.Configuration;
        Assert.Equal("Summer", config.Name); Assert.Equal("PKR", config.Currency);
        Assert.Equal("all", config.Qualifying.Mode); Assert.Null(config.Reward);
        Assert.Equal("manual", config.Application.Method); Assert.Null(config.Application.Coupon);
        Assert.Empty(config.Availability.StoreIds); Assert.Equal("both", config.Availability.Channel);
        Assert.Equal("UTC", config.Availability.TimeZone); Assert.Null(config.Availability.StartsAt); Assert.Empty(config.Availability.Weekdays);
        Assert.Null(config.Conditions.MinimumSpendMinor); Assert.Null(config.Usage.TotalUses); Assert.Equal("everyone", config.Audience.Kind);
        Assert.Equal("exclusive", config.Combination.Mode); Assert.Empty(config.Combination.Groups);
        Assert.Empty(DiscountData<DataListResponse<DiscountSummary>>(await service.DiscountsAsync(platform.User.OrganizationId, new(), default)).Items);
        await AssertDiscountStatus(404, () => service.DiscountAsync(platform.User.OrganizationId, result.Id, default));
        await AssertDiscountStatus(404, () => service.DiscountsAsync(Guid.NewGuid(), new(), default));
        var session = await f.Context.Set<Session>().SingleAsync(x => x.Id == platform.Session.Id); session.Revoked = true; await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        await AssertDiscountStatus(401, () => service.DiscountsAsync(f.Actor.OrganizationId, new(), default));
    }

    [Fact]
    public async Task ReplacingConfigurationClearsRemovedRulesAndPreservesHistoryAndPolicy()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
        var input = BasicDiscount();
        input.Application = new() { Method = "coupon", Coupon = "  save_10 " };
        input.Availability = new() { StoreIds = [f.Store.Id, f.Store.Id], Channel = "pos", StartsAt = DateTimeOffset.UtcNow, TimeZone = "Asia/Karachi", Weekdays = [1, 1], DailyStart = new(9, 0), DailyEnd = new(17, 0) };
        input.Conditions = new() { MinimumSpendMinor = 1000, MaximumSavingMinor = 500 };
        input.Usage = new() { UsesPerCustomer = 1 };
        input.Audience = new() { Kind = "group", Reference = new() { Provider = "crm", SubjectType = "membership", ExternalId = "gold" } };
        input.Combination = new() { Mode = "combinable", Groups = ["product"], Priority = 3 };
        var created = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, input, 0, Key(), default));
        Assert.Equal("SAVE_10", created.Configuration.Application.Coupon);
        Assert.Single(created.Configuration.Availability.StoreIds);
        await service.SaveDiscountPolicyAsync(org, new() { ProductIds = [f.Product.Id, f.Product.Id] }, Key(), default);
        var replaced = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, created.Id, BasicDiscount("Replaced"), 1, Key(), default));
        Assert.Equal(2, replaced.Revision); Assert.Null(replaced.Configuration.Application.Coupon); Assert.Empty(replaced.Configuration.Availability.StoreIds);
        Assert.Null(replaced.Configuration.Availability.StartsAt); Assert.Empty(replaced.Configuration.Availability.Weekdays); Assert.Null(replaced.Configuration.Conditions.MinimumSpendMinor);
        Assert.Null(replaced.Configuration.Usage.UsesPerCustomer); Assert.Equal("everyone", replaced.Configuration.Audience.Kind); Assert.Empty(replaced.Configuration.Combination.Groups);
        Assert.Empty(await f.Context.Set<DiscountReference>().Where(x => x.DiscountId == created.Id).ToListAsync());
        Assert.Equal(new[] { f.Product.Id }, DiscountData<PolicyView>(await service.DiscountPolicyAsync(org, default)).ProductIds);
        var versions = DiscountData<DataListResponse<VersionView>>(await service.DiscountHistoryAsync(org, created.Id, new(), default));
        Assert.Equal(new long[] { 2, 1 }, versions.Items.Select(x => x.Revision));
        Assert.Equal("SAVE_10", versions.Items[1].Configuration.Application.Coupon);
        Assert.Equal(2, await f.Context.Set<DiscountConfigurationVersion>().CountAsync());
    }

    [Fact]
    public async Task ForeignReferencesAndOrganizationCurrencyAreRejectedWithoutLeakingRecords()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
        var category = new Category { OrganizationId = platform.User.OrganizationId, Name = "Foreign" };
        var product = new Product { OrganizationId = platform.User.OrganizationId, CategoryId = category.Id, Name = "Foreign", Sku = "FOREIGN" };
        var store = new Location { OrganizationId = platform.User.OrganizationId, Name = "Foreign" }; f.Context.AddRange(category, product, store); await f.Context.SaveChangesAsync();
        foreach (var input in new[] {
            new ConfigurationInput { Name = "X", Benefit = new Percentage { BasisPoints = 1000 }, Qualifying = new() { Mode = "categories", CategoryIds = [category.Id] } },
            new ConfigurationInput { Name = "X", Benefit = new Percentage { BasisPoints = 1000 }, Qualifying = new() { Mode = "products", ProductIds = [product.Id] } },
            new ConfigurationInput { Name = "X", Benefit = new Percentage { BasisPoints = 1000 }, Availability = new() { StoreIds = [store.Id] } },
            new ConfigurationInput { Name = "X", Benefit = new Percentage { BasisPoints = 1000 }, Qualifying = new() { ExcludedProductIds = [product.Id] } },
            new ConfigurationInput { Name = "X", Benefit = new FreeGift { RewardQuantity = 1 }, Reward = new() { Mode = "products", ProductIds = [product.Id] } },
            new ConfigurationInput { Name = "X", Benefit = new Percentage { BasisPoints = 1000 }, Currency = "USD" }
        }) await AssertDiscountStatus(400, () => service.SaveDiscountAsync(org, null, input, 0, Key(), default));
        await AssertDiscountStatus(400, () => service.SaveDiscountPolicyAsync(org, new() { ProductIds = [product.Id] }, Key(), default));
        Assert.Empty(await f.Context.Set<DiscountConfiguration>().ToArrayAsync());
    }

    [Fact]
    public async Task GlobalExclusionsOverrideBothSelectionsWithoutChangingIndividualConfigurations()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
        var input = new ConfigurationInput { Name = "Gift", Benefit = new FreeGift { RewardQuantity = 1 },
            Qualifying = new() { Mode = "products", ProductIds = [f.Product.Id] }, Reward = new() { Mode = "products", ProductIds = [f.Product.Id] } };
        var discount = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, input, 0, Key(), default));
        Assert.True(await f.UnitOfWork.AlphaRepository.HasDependenciesAsync("product", f.Product.Id, default));
        var policyKey = Key();
        await service.SaveDiscountPolicyAsync(org, new() { ProductIds = [f.Product.Id] }, policyKey, default);
        await service.SaveDiscountPolicyAsync(org, new() { ProductIds = [f.Product.Id] }, policyKey, default);
        var blocked = DiscountData<DiscountView>(await service.DiscountAsync(org, discount.Id, default));
        Assert.Equal(1, blocked.Revision); Assert.Equal(1, blocked.GlobalExclusionRevision); Assert.False(blocked.Readiness.ConfigurationReady);
        Assert.Contains("unavailable-or-excluded-references", blocked.Readiness.Blockers);
        await AssertDiscountStatus(409, () => service.DiscountLifecycleAsync(org, discount.Id, new() { ExpectedRevision = 1, State = "configured" }, Key(), default));
        await AssertDiscountStatus(400, () => service.SaveDiscountAsync(org, null, input, 0, Key(), default));
        await AssertDiscountStatus(409, () => service.SaveDiscountPolicyAsync(org, new() { ProductIds = [], ExpectedRevision = 0 }, Key(), default));
        await service.SaveDiscountPolicyAsync(org, new() { ProductIds = [], ExpectedRevision = 1 }, Key(), default);
        Assert.True(DiscountData<DiscountView>(await service.DiscountAsync(org, discount.Id, default)).Readiness.ConfigurationReady);
        var history = DiscountData<DataListResponse<PolicyVersionView>>(await service.DiscountPolicyHistoryAsync(org, new(), default));
        Assert.Equal(2, history.TotalCount); Assert.Empty(history.Items[0].ProductIds); Assert.Single(history.Items[1].ProductIds);
    }

    [Fact]
    public async Task RevisionsIdempotencyCouponsAndArchivePreserveSafeLifecycle()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
        var input = BasicDiscount(); input.Application = new() { Method = "coupon", Coupon = "SAVE" }; var key = Key();
        var discount = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, input, 0, key, default));
        Assert.Equal(discount.Id, DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, input, 0, key, default)).Id);
        Assert.Single(await f.Context.Set<DiscountConfigurationVersion>().ToListAsync());
        await AssertDiscountStatus(409, () => service.SaveDiscountAsync(platform.User.OrganizationId, null, input, 0, key, default));
        input.Name = "Changed"; await AssertDiscountStatus(409, () => service.SaveDiscountAsync(org, null, input, 0, key, default));
        input.Application.Coupon = "save"; await AssertDiscountStatus(400, () => service.SaveDiscountAsync(org, null, input, 0, Key(), default));
        await service.SaveDiscountAsync(platform.User.OrganizationId, null, input, 0, Key(), default);
        await AssertDiscountStatus(409, () => service.SaveDiscountAsync(org, discount.Id, BasicDiscount(), 0, Key(), default));
        var configured = DiscountData<DiscountView>(await service.DiscountLifecycleAsync(org, discount.Id, new() { ExpectedRevision = 1, State = "configured" }, Key(), default));
        Assert.Equal("configured", configured.State); Assert.False(configured.Readiness.Executable);
        await service.DiscountLifecycleAsync(org, discount.Id, new() { ExpectedRevision = 2, State = "paused" }, Key(), default);
        var archived = DiscountData<DiscountView>(await service.DiscountLifecycleAsync(org, discount.Id, new() { ExpectedRevision = 3, State = "archived" }, Key(), default));
        Assert.Equal(4, archived.Revision);
        await AssertDiscountStatus(409, () => service.SaveDiscountAsync(org, discount.Id, BasicDiscount(), 4, Key(), default));
        await AssertDiscountStatus(409, () => service.DiscountLifecycleAsync(org, discount.Id, new() { ExpectedRevision = 4, State = "draft" }, Key(), default));
        Assert.Equal(4, (await f.Context.Set<DiscountConfigurationVersion>().Where(x => x.DiscountId == discount.Id).ToArrayAsync()).Length);
        Assert.Equal(4, await f.Context.Set<AuditEvent>().CountAsync(x => x.OrganizationId == org && x.Action.StartsWith("Alpha.Discount")));
        f.Context.ChangeTracker.Clear();
        f.Context.Remove(await f.Context.Set<DiscountConfiguration>().SingleAsync(x => x.Id == discount.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task DiscountDirectorySearchPaginationAndUnavailableReferencesStayScoped()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
        var input = BasicDiscount("apple"); input.Availability.StoreIds = [f.Store.Id]; input.Qualifying = new() { Mode = "products", ProductIds = [f.Product.Id] };
        var first = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, input, 0, Key(), default));
        await service.SaveDiscountAsync(org, null, BasicDiscount("Apricot"), 0, Key(), default);
        await service.SaveDiscountAsync(org, null, BasicDiscount("zebra"), 0, Key(), default);
        await service.SaveDiscountAsync(platform.User.OrganizationId, null, BasicDiscount("apple foreign"), 0, Key(), default);
        var page = DiscountData<DataListResponse<DiscountSummary>>(await service.DiscountsAsync(org, new() { SearchString = "AP", PageSize = 1, CurrentPage = 2 }, default));
        Assert.Equal(2, page.TotalCount); Assert.Equal("Apricot", Assert.Single(page.Items).Name); Assert.False(page.Items[0].Executable);
        Assert.Empty(DiscountData<DataListResponse<DiscountSummary>>(await service.DiscountsAsync(org, new() { CurrentPage = 100 }, default)).Items);
        Assert.True(await f.UnitOfWork.AlphaRepository.HasDependenciesAsync("store", f.Store.Id, default));
        var product = await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id); product.IsActive = false; await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var detail = DiscountData<DiscountView>(await service.DiscountAsync(org, first.Id, default));
        Assert.False(detail.Readiness.ConfigurationReady); Assert.Equal("products", detail.Configuration.Qualifying.Mode); Assert.Equal(new[] { f.Product.Id }, detail.Configuration.Qualifying.ProductIds);
    }

    [Fact]
    public async Task SavingDiscountsNeverChangesCashierQuoteDraftOrCompletion()
    {
        using var f = await Fixture.Create(); var saved = DiscountData<AlphaDTO.DraftView>(await f.Service.SaveDraftAsync(Guid.NewGuid(), f.Input(), Key(), default));
        var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session);
        await service.SaveDiscountAsync(f.Actor.OrganizationId, null, BasicDiscount(), 0, Key(), default);
        await service.SaveDiscountPolicyAsync(f.Actor.OrganizationId, new() { ProductIds = [f.Product.Id] }, Key(), default);
        var quote = DiscountData<AlphaDTO.QuoteView>(await f.Service.QuoteDraftAsync(saved.Id, new() { RegisterId = f.Register.Id, Currency = "PKR", ExpectedRevision = saved.Revision, Lines = f.Input().Lines }, Key(), default));
        Assert.Equal(saved.TotalCents, quote.TotalCents);
        var completed = DiscountData<AlphaDTO.DraftView>(await f.Service.CompleteDraftAsync(saved.Id, new() { ExpectedRevision = saved.Revision }, Key(), default));
        Assert.Equal(saved.Revision + 1, completed.Revision); Assert.Equal(saved.TotalCents, completed.TotalCents); Assert.Equal("completed", completed.Status);
        Assert.Empty(await f.Context.Set<Sale>().ToListAsync()); Assert.Empty(await f.Context.Set<Payment>().ToListAsync());
        Assert.Single(await f.Context.Set<StockMovement>().ToListAsync());
    }

    [Fact]
    public async Task TypeReplacementClearsRewardReferencesAndHistoryCannotBeModified()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
        var input = new ConfigurationInput { Name = "Buy/get", Benefit = new BuyGet { BuyQuantity = 2, RewardQuantity = 1 },
            Qualifying = new() { Mode = "categories", CategoryIds = [f.Product.CategoryId] }, Reward = new() { Mode = "products", ProductIds = [f.Product.Id] } };
        var created = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, null, input, 0, Key(), default));
        Assert.Equal(2, await f.Context.Set<DiscountReference>().CountAsync(x => x.DiscountId == created.Id));
        var updated = DiscountData<DiscountView>(await service.SaveDiscountAsync(org, created.Id, BasicDiscount(), 1, Key(), default));
        Assert.Null(updated.Configuration.Reward); Assert.Equal("all", updated.Configuration.Qualifying.Mode);
        Assert.Empty(await f.Context.Set<DiscountReference>().Where(x => x.DiscountId == created.Id).ToArrayAsync());
        var history = await f.Context.Set<DiscountConfigurationVersion>().SingleAsync(x => x.DiscountId == created.Id && x.Revision == 1);
        history.State = "archived";
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task GlobalPolicyReadDoesNotWriteAndInactiveOwnProductsCanRemainExcluded()
    {
        using var f = await Fixture.Create(); var platform = await f.AddActor(UserRole.PlatformAdmin, true); var service = f.For(platform.User, platform.Session); var org = f.Actor.OrganizationId;
        Assert.Equal(0, DiscountData<PolicyView>(await service.DiscountPolicyAsync(org, default)).Revision);
        Assert.Empty(DiscountData<DataListResponse<PolicyVersionView>>(await service.DiscountPolicyHistoryAsync(org, new(), default)).Items);
        Assert.Empty(await f.Context.Set<DiscountExclusionPolicy>().ToArrayAsync());
        var product = await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id); product.IsActive = false; await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        var policy = DiscountData<PolicyView>(await service.SaveDiscountPolicyAsync(org, new() { ProductIds = [f.Product.Id] }, Key(), default));
        Assert.Equal(new[] { f.Product.Id }, policy.ProductIds);
        await AssertDiscountStatus(400, () => service.SaveDiscountPolicyAsync(org, new() { ExpectedRevision = 1, ProductIds = [Guid.Empty] }, Key(), default));
    }

    [Fact]
    public void TargetMembershipExclusionsAlwaysWin()
    {
        var product = Guid.NewGuid(); var category = Guid.NewGuid(); var target = new Target { Mode = "categories", CategoryIds = [category] };
        Assert.True(DiscountTargeting.Includes(target, product, category, new HashSet<Guid>()));
        Assert.False(DiscountTargeting.Includes(target, product, category, new HashSet<Guid> { product }));
        target.ExcludedProductIds = [product]; Assert.False(DiscountTargeting.Includes(target, product, category, new HashSet<Guid>()));
        target.ExcludedProductIds = []; target.ExcludedCategoryIds = [category]; Assert.False(DiscountTargeting.Includes(target, product, category, new HashSet<Guid>()));
    }
}
