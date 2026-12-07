using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FinHub.Api.Tests.Controllers;

[TestClass]
public sealed class ReportsControllerTests
{
    [TestMethod]
    [DataRow("/api/reports")]
    [DataRow("/api/reports/preview")]
    [DataRow("/api/reports/pdf")]
    public async Task Endpoints_RequireAnAuthenticatedUser(string path)
    {
        using WebApplicationFactory<Program> factory = new();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
