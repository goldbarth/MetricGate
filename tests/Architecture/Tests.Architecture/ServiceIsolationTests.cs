using NetArchTest.Rules;
using Shouldly;

namespace Tests.Architecture;

/// <summary>
/// Cross-service isolation. The three services share no code: they communicate only over HTTP and
/// Kafka ([ADR-006]). No layer of one service may take a code dependency on another service's
/// assemblies — a violation would couple them at build time and defeat independent deployability.
/// </summary>
public class ServiceIsolationTests
{
    public static IEnumerable<object[]> ServiceLayers =>
        from service in Conventions.Services
        from layer in Conventions.Layers
        select new object[] { service, layer };

    [Theory]
    [MemberData(nameof(ServiceLayers))]
    public void Service_layer_does_not_depend_on_other_services(string service, string layer)
    {
        var otherServices = Conventions.Services.Where(s => s != service).ToArray();

        var result = Types.InAssembly(Conventions.Load(service, layer))
            .ShouldNot()
            .HaveDependencyOnAny(otherServices)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue($"{service}.{layer} — {Conventions.Describe(result)}");
    }
}
