using CounterQuote.Api.Pricing;
using CounterQuote.Api.Pricing.Models;

namespace CounterQuote.Api.Tests;

public class InputPrecisionTests
{
    private readonly DesignValidator _validator = new();

    [Fact]
    public void Six_fractional_digits_are_accepted()
    {
        string design = TestFixtures.SimpleRectangle("84.123456");

        Assert.NotNull(_validator.ValidateJson(design));
    }

    [Fact]
    public void Seven_fractional_digits_are_rejected()
    {
        string design = TestFixtures.SimpleRectangle("84.1234567");

        DesignValidationException exception = Assert.Throws<DesignValidationException>(
            () => _validator.ValidateJson(design));

        Assert.Contains("at most 6 fractional digits", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Trailing_zero_scale_beyond_six_digits_is_rejected()
    {
        string design = TestFixtures.SimpleRectangle("84.0000000");

        Assert.Throws<DesignValidationException>(() => _validator.ValidateJson(design));
    }
}
