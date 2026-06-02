using NetArchTest.Rules;
using Shouldly;

namespace Tests.Architecture;

/// <summary>
/// Clean Architecture layer rules, applied to every service. The dependency direction must point
/// inward only: Api → Infrastructure → Application → Domain. Contracts are pure DTOs and depend on
/// nothing. Violations mean an inner layer has reached outward and the boundary has leaked.
/// </summary>
public class LayerDependencyTests
{
    public static IEnumerable<object[]> Services => Conventions.Services.Select(s => new object[] { s });

    // ── Domain is the core: it depends on no other layer of its own service ──
    [Theory]
    [MemberData(nameof(Services))]
    public void Domain_does_not_depend_on_outer_layers(string service)
    {
        var result = Types.InAssembly(Conventions.Load(service, "Domain"))
            .ShouldNot()
            .HaveDependencyOnAny(
                $"{service}.Application",
                $"{service}.Infrastructure",
                $"{service}.Api",
                $"{service}.Contracts")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Conventions.Describe(result));
    }

    // ── Contracts are transport DTOs: they depend on no other layer ──
    [Theory]
    [MemberData(nameof(Services))]
    public void Contracts_do_not_depend_on_other_layers(string service)
    {
        var result = Types.InAssembly(Conventions.Load(service, "Contracts"))
            .ShouldNot()
            .HaveDependencyOnAny(
                $"{service}.Domain",
                $"{service}.Application",
                $"{service}.Infrastructure",
                $"{service}.Api")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Conventions.Describe(result));
    }

    // ── Application orchestrates Domain; it must not reach into Infrastructure or Api ──
    [Theory]
    [MemberData(nameof(Services))]
    public void Application_does_not_depend_on_infrastructure_or_api(string service)
    {
        var result = Types.InAssembly(Conventions.Load(service, "Application"))
            .ShouldNot()
            .HaveDependencyOnAny($"{service}.Infrastructure", $"{service}.Api")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Conventions.Describe(result));
    }

    // ── Infrastructure implements ports; it must not depend on the Api host ──
    [Theory]
    [MemberData(nameof(Services))]
    public void Infrastructure_does_not_depend_on_api(string service)
    {
        var result = Types.InAssembly(Conventions.Load(service, "Infrastructure"))
            .ShouldNot()
            .HaveDependencyOn($"{service}.Api")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Conventions.Describe(result));
    }
}
