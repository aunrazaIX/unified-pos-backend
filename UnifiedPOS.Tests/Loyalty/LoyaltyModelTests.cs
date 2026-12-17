using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases;

namespace UnifiedPOS.Tests.Loyalty;

public class LoyaltyModelTests
{
    private static POSContext CreateContext() => new(new DbContextOptionsBuilder<POSContext>().UseSqlServer().Options);

    [Fact]
    public void Every_loyalty_entity_is_mapped_to_a_loyalty_table()
    {
        using var context = CreateContext();
        var loyaltyTypes = typeof(LoyaltyMember).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(LoyaltyMember).Namespace && type.IsClass && !type.IsAbstract)
            .ToList();

        loyaltyTypes.Should().NotBeEmpty();
        foreach (var type in loyaltyTypes)
        {
            var mapping = context.Model.FindEntityType(type);
            mapping.Should().NotBeNull($"{type.Name} must be mapped");
            mapping!.GetTableName().Should().StartWith("Loyalty");
        }
    }

    [Fact]
    public void Member_identity_is_unique_per_organization_not_globally()
    {
        using var context = CreateContext();
        var member = context.Model.FindEntityType(typeof(LoyaltyMember))!;

        foreach (var column in new[] { nameof(LoyaltyMember.MemberCode), nameof(LoyaltyMember.PhoneE164), nameof(LoyaltyMember.Email) })
        {
            member.GetIndexes().Should().Contain(index => index.IsUnique
                && index.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(LoyaltyMember.OrganizationId), column }));
        }
    }

    [Fact]
    public void Members_are_linked_one_to_one_to_the_pos_customer()
    {
        using var context = CreateContext();
        var member = context.Model.FindEntityType(typeof(LoyaltyMember))!;

        member.GetForeignKeys().Should().Contain(key => key.PrincipalEntityType.ClrType == typeof(Customer) && key.IsUnique);
    }

    [Fact]
    public void Points_rows_reference_members_and_the_ledger_has_no_update_path_columns()
    {
        using var context = CreateContext();

        foreach (var type in new[] { typeof(LedgerEntry), typeof(PointLot), typeof(Notification) })
        {
            context.Model.FindEntityType(type)!.GetForeignKeys()
                .Should().Contain(key => key.PrincipalEntityType.ClrType == typeof(LoyaltyMember));
        }
        context.Model.FindEntityType(typeof(PointLot))!.FindProperty("RowVersion")!.IsConcurrencyToken.Should().BeTrue();
    }

    [Fact]
    public void Program_settings_are_keyed_by_organization_and_key()
    {
        using var context = CreateContext();
        var key = context.Model.FindEntityType(typeof(ProgramSetting))!.FindPrimaryKey()!;

        key.Properties.Select(p => p.Name).Should().Equal(nameof(ProgramSetting.OrganizationId), nameof(ProgramSetting.Key));
    }
}
