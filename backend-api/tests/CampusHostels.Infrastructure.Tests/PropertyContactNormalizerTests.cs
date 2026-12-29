using CampusHostels.API.Application.Services;
using Xunit;

namespace CampusHostels.Infrastructure.Tests;

public class PropertyContactNormalizerTests
{
    [Theory]
    [InlineData("024 123 4567", "+233241234567")]
    [InlineData("0241234567", "+233241234567")]
    [InlineData("+233 24-123-4567", "+233241234567")]
    [InlineData("233241234567", "+233241234567")]
    [InlineData("00233241234567", "+233241234567")]
    [InlineData("241234567", "+233241234567")]
    [InlineData("+27 82 123 4567", "+27821234567")]
    public void Valid_numbers_are_normalised_to_international_format(string input, string expected)
    {
        Assert.True(PropertyContactNormalizer.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_values_are_accepted_and_clear_the_number(string? input)
    {
        Assert.True(PropertyContactNormalizer.TryNormalize(input, out var normalized));
        Assert.Null(normalized);
    }

    [Theory]
    [InlineData("call me")]
    [InlineData("024-abc-4567")]
    [InlineData("12345")]
    [InlineData("+1234567890123456")]
    [InlineData("<script>")]
    public void Invalid_numbers_are_rejected(string input)
    {
        Assert.False(PropertyContactNormalizer.TryNormalize(input, out _));
    }
}
