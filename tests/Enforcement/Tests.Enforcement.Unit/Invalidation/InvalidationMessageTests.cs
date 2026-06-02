using System.Text.Json;
using Enforcement.Application.Invalidation;
using Shouldly;

namespace Tests.Enforcement.Unit.Invalidation;

public sealed class InvalidationMessageTests
{
    // ── Trace context round-trips over the wire (#63) ──

    [Fact]
    public void Serialize_Then_Deserialize_PreservesTraceContext()
    {
        var original = new InvalidationMessage(
            InvalidationEventType.PlanUpdated,
            """{"PlanId":"a"}""",
            TraceParent: "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01",
            TraceState: "vendor=value");

        var roundTripped = JsonSerializer.Deserialize<InvalidationMessage>(
            JsonSerializer.Serialize(original));

        roundTripped.ShouldNotBeNull();
        roundTripped.EventType.ShouldBe(original.EventType);
        roundTripped.Payload.ShouldBe(original.Payload);
        roundTripped.TraceParent.ShouldBe(original.TraceParent);
        roundTripped.TraceState.ShouldBe(original.TraceState);
    }

    // ── Back-compat: messages published before #63 carried no trace fields ──

    [Fact]
    public void Deserialize_LegacyMessageWithoutTraceFields_DefaultsToNull()
    {
        const string legacy = """{"EventType":"PlanUpdated","Payload":"{\"PlanId\":\"a\"}"}""";

        var message = JsonSerializer.Deserialize<InvalidationMessage>(legacy);

        message.ShouldNotBeNull();
        message.EventType.ShouldBe("PlanUpdated");
        message.TraceParent.ShouldBeNull();
        message.TraceState.ShouldBeNull();
    }
}
