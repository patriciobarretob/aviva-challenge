namespace Payments.IntegrationTests;

public class StartupTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void The_api_does_not_start_without_a_provider_api_key(string? apiKey)
    {
        using var factory = new PaymentsApiFactory(apiKey: apiKey);

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("PROVIDER_API_KEY", ex.ToString());
    }
}
