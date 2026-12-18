using System.Text.Json;
using Shouldly;

namespace Tests.Architecture;

public class OpenApiContractTests
{
    [Theory]
    [InlineData("plans.json", "/internal/tenants/{id}/subtree", "get")]
    [InlineData("usage.json", "/api/reports/usage/{tenantId}", "get")]
    [InlineData("enforcement.json", "/check", "post")]
    public void BuildSpecContainsExpectedRoute(
        string fileName, string route, string method)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MetricGate.slnx")))
        {
            root = root.Parent;
        }

        root.ShouldNotBeNull("The tests must run from a build of MetricGate.slnx");
        var path = Path.Combine(root.FullName, "contracts", "openapi", fileName);
        File.Exists(path).ShouldBeTrue($"The solution build should generate {path}");

        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var paths = document.RootElement.GetProperty("paths");
        paths.TryGetProperty(route, out var operation).ShouldBeTrue($"{fileName} should contain {route}");
        operation.TryGetProperty(method, out _).ShouldBeTrue($"{fileName} should document {method} {route}");
    }
}
