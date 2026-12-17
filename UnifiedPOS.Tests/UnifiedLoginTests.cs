using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.DTOs;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;

namespace UnifiedPOS.Tests;

public class UnifiedLoginTests
{
    [Fact]
    public void LoginAcceptsExistingShortPassword()
    {
        var login = new AuthDTO.LoginRequest { UserName = "existing-user", Password = "123456789" };
        var errors = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.True(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(login,
            new System.ComponentModel.DataAnnotations.ValidationContext(login), errors, true));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("12345678", false)]
    [InlineData("Test4321#", true)]
    public void AccountCreationValidatesPasswordInBothContracts(string? password, bool expected)
    {
        AssertPasswordValidation(password!, expected);
    }

    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void AccountCreationEnforcesPasswordMaximum(int length, bool expected)
    {
        AssertPasswordValidation(new string('x', length), expected);
    }

    private static void AssertPasswordValidation(string password, bool expected)
    {
        object[] requests =
        [
            new AuthDTO.UserRequest { UserName = "new-user", Password = password },
            new AlphaDTO.AccountInput { UserName = "new-user", Password = password }
        ];
        foreach (var request in requests)
        {
            var errors = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            Assert.Equal(expected, System.ComponentModel.DataAnnotations.Validator.TryValidateObject(request,
                new System.ComponentModel.DataAnnotations.ValidationContext(request), errors, true));
        }
    }

    [Fact]
    public void StaffLoginDoesNotRequireOrganizationIdentity()
    {
        // OrganizationId exists only for loyalty customers (isCustomer: true); a staff login never needs it.
        Assert.Equal(typeof(Guid?), typeof(AuthDTO.LoginRequest).GetProperty("OrganizationId")!.PropertyType);
        Assert.NotNull(typeof(AuthDTO.LoginRequest).GetProperty("Password"));
        var staff = new AuthDTO.LoginRequest { UserName = "cashier", Password = "secret-password" };
        Assert.True(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(staff,
            new System.ComponentModel.DataAnnotations.ValidationContext(staff), [], true));
    }

    [Fact]
    public void CustomerLoginNeedsOrganizationPhoneAndCodeInsteadOfCredentials()
    {
        var customer = new AuthDTO.LoginRequest { IsCustomer = true };
        var errors = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(customer,
            new System.ComponentModel.DataAnnotations.ValidationContext(customer), errors, true));
        Assert.Equal(["Code", "OrganizationId", "Phone"], errors.SelectMany(x => x.MemberNames).Order().ToArray());

        customer = new AuthDTO.LoginRequest { IsCustomer = true, OrganizationId = Guid.NewGuid(), Phone = "+13465550123", Code = "123456" };
        Assert.True(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(customer,
            new System.ComponentModel.DataAnnotations.ValidationContext(customer), [], true));
    }

    [Fact]
    public void DatabaseEnforcesGlobalUsernameUniquenessAndRegisterAssignmentIntegrity()
    {
        using var context = new POSContext(new DbContextOptionsBuilder<POSContext>().UseSqlServer().Options);
        var user = context.Model.FindEntityType(typeof(User))!;
        Assert.Contains(user.GetIndexes(), x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(["NormalizedUserName"]));
        var assignment = context.Model.FindEntityType(typeof(UserRegister))!;
        Assert.Equal(new[] { "UserId", "RegisterId" }, assignment.FindPrimaryKey()!.Properties.Select(p => p.Name));
        Assert.Equal(2, assignment.GetForeignKeys().Count());
    }
}
