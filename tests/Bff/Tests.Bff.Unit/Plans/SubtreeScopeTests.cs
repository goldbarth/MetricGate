using Bff.Plans;
using Shouldly;

namespace Tests.Bff.Unit.Plans;

// Read-path application of the shared containment rule (ADR-013): the read must not serve foreign
// subtrees. The rule itself is exercised in SubtreeContainmentTests; here we assert the read path
// acts on the verdict — refuses out-of-subtree roots and otherwise returns the rooted subtree.
public sealed class SubtreeScopeTests
{
    private static readonly Guid Caller = Guid.NewGuid();
    private static readonly Guid Child = Guid.NewGuid();
    private static readonly Guid Grandchild = Guid.NewGuid();
    private static readonly Guid Foreign = Guid.NewGuid();

    // The caller's subtree as fetched from Plans: caller → child → grandchild.
    private static readonly TenantNode[] CallerSubtree =
    [
        new(Caller, "Caller", "Reseller", null, DateTimeOffset.UnixEpoch),
        new(Child, "Child", "SubReseller", Caller, DateTimeOffset.UnixEpoch),
        new(Grandchild, "Grandchild", "Customer", Child, DateTimeOffset.UnixEpoch),
    ];

    [Fact]
    public void ForeignRoot_IsRefused()
    {
        SubtreeScope.Scoped(CallerSubtree, Caller, Foreign).ShouldBeNull();
    }

    [Fact]
    public void CallerRoot_ReturnsWholeSubtree()
    {
        var scoped = SubtreeScope.Scoped(CallerSubtree, Caller, Caller);

        scoped.ShouldNotBeNull();
        scoped.Select(n => n.Id).ShouldBe(new[] { Caller, Child, Grandchild }, ignoreOrder: true);
    }

    [Fact]
    public void InnerNode_ReturnsThatNodeRerooted_WithoutAncestors()
    {
        var scoped = SubtreeScope.Scoped(CallerSubtree, Caller, Child);

        scoped.ShouldNotBeNull();
        scoped.Select(n => n.Id).ShouldBe(new[] { Child, Grandchild }, ignoreOrder: true);
        scoped.ShouldNotContain(n => n.Id == Caller); // ancestor not served
    }

    [Fact]
    public void CallerOwnRoot_EmptyHierarchy_ReturnsEmpty_NotError()
    {
        // Caller's own tenant not provisioned in Plans → empty hierarchy. Reading their own root must
        // yield an empty subtree, not a 403 (null) and not a crash (formerly First() on an empty set).
        var scoped = SubtreeScope.Scoped([], Caller, Caller);

        scoped.ShouldNotBeNull();
        scoped.ShouldBeEmpty();
    }
}
