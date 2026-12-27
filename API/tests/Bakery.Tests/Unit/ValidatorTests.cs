using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Validators;

namespace Bakery.Tests.Unit;

public class ValidatorTests
{
    [Theory]
    [InlineData("9876543210", "9876543210")]
    [InlineData("+919876543210", "9876543210")]
    [InlineData("919876543210", "9876543210")]
    [InlineData("09876543210", "9876543210")]
    [InlineData("+91 98765-43210", "9876543210")]
    [InlineData("6000000000", "6000000000")]
    public void IndianMobile_AcceptsAndNormalises(string input, string expected)
    {
        Assert.True(IndianMobile.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("5876543210")]
    [InlineData("987654321")]
    [InlineData("98765432100")]
    [InlineData("abcdefghij")]
    [InlineData("+449876543210")]
    public void IndianMobile_RejectsInvalid(string? input) =>
        Assert.False(IndianMobile.TryNormalize(input, out _));

    [Theory]
    [InlineData("Passw0rd!", true)]
    [InlineData("short1!A", true)]
    [InlineData("nouppercase1!", false)]
    [InlineData("NOLOWERCASE1!", false)]
    [InlineData("NoDigits!!", false)]
    [InlineData("NoSpecial11", false)]
    [InlineData("Sh0rt!", false)]
    public void RegisterValidator_EnforcesPasswordPolicy(string password, bool valid)
    {
        var result = new RegisterRequestValidator().Validate(
            new RegisterRequest("Name", "a@b.com", "9876543210", password, password));
        Assert.Equal(valid, result.IsValid);
    }

    [Theory]
    [InlineData("700001", true)]
    [InlineData("012345", false)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("abcdef", false)]
    public void AddressValidator_ChecksPincode(string pincode, bool valid)
    {
        var result = new SaveAddressRequestValidator().Validate(
            new SaveAddressRequest("1 Main St", null, "Kolkata", "West Bengal", pincode, null, Bakery.Domain.Enums.AddressType.Home, false));
        Assert.Equal(valid, result.IsValid);
    }
}
