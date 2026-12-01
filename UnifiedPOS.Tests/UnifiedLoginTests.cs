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
    public void LoginDoesNotRequireOrganizationIdentity()
    {
        Assert.Null(typeof(AuthDTO.LoginRequest).GetProperty("OrganizationId"));
        Assert.NotNull(typeof(AuthDTO.LoginRequest).GetProperty("Password"));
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
