using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace CampusHostels.Api.IntegrationTests;

public class PropertiesApiTests : IClassFixture<CampusHostelsApiFactory>
{
    private readonly CampusHostelsApiFactory _factory;

    public PropertiesApiTests(CampusHostelsApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetProperties_ReturnsOk()
    {
        await _factory.EnsureDatabaseCreatedAsync();
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/api/properties");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }
}
