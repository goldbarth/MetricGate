using System.Reflection;
using NetArchTest.Rules;

namespace Tests.Architecture;

/// <summary>
/// Shared anchors for the architecture suite. Each service follows the same Clean Architecture
/// project layout (Domain → Application → Infrastructure → Api, with Contracts as pure DTOs), so
/// the rules are expressed once and applied to every service by name.
/// </summary>
internal static class Conventions
{
    internal static readonly string[] Services = ["Plans", "Enforcement", "Usage"];

    internal static readonly string[] Layers = ["Domain", "Application", "Infrastructure", "Contracts", "Api"];

    /// <summary>Loads a service layer assembly by its project/assembly name, e.g. "Plans.Domain".</summary>
    internal static Assembly Load(string service, string layer) => Assembly.Load($"{service}.{layer}");

    /// <summary>Human-readable list of the types that violated a rule, for the assertion message.</summary>
    internal static string Describe(NetArchTest.Rules.TestResult result) =>
        result.IsSuccessful
            ? string.Empty
            : "Violating types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
