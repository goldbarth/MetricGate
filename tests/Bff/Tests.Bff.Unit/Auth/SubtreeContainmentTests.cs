using Bff.Auth;
using Bff.Plans;
using Shouldly;

namespace Tests.Bff.Unit.Auth;

// The shared containment rule, tested once and exhaustively over every containment edge (ADR-012
// test parity). Per-path application (read serves, mutation 403s) is covered separately.
public sealed class SubtreeContainmentTests
{
    // root ─ branch ─ sub ─ customer
    //      └ sibling
    private static readonly Guid Root = Guid.NewGuid();
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid Sibling = Guid.NewGuid();
    private static readonly Guid Sub = Guid.NewGuid();
    private static readonly Guid Customer = Guid.NewGuid();

    // Hierarchy as the BFF would fetch it rooted at 'branch': branch + its descendants only.
    private static readonly TenantNode[] BranchSubtree =
    [
        Node(Branch, null),
        Node(Sub, Branch),
        Node(Customer, Sub),
    ];

    private static TenantNode Node(Guid id, Guid? parent) =>
        new(id, id.ToString(), "Tenant", parent, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Self_IsContained() =>
        SubtreeContainment.Contains(BranchSubtree, Branch, Branch).ShouldBeTrue();

    [Fact]
    public void DirectChild_IsContained() =>
        SubtreeContainment.Contains(BranchSubtree, Branch, Sub).ShouldBeTrue();

    [Fact]
    public void DeepestDescendant_IsContained() =>
        SubtreeContainment.Contains(BranchSubtree, Branch, Customer).ShouldBeTrue();

    [Fact]
    public void Sibling_OutsideRoot_IsNotContained()
    {
        // Full hierarchy including a sibling branch; the sibling is not under 'branch'.
        TenantNode[] full =
        [
            Node(Root, null),
            Node(Branch, Root),
            Node(Sibling, Root),
            Node(Sub, Branch),
        ];
        SubtreeContainment.Contains(full, Branch, Sibling).ShouldBeFalse();
    }

    [Fact]
    public void Ancestor_IsNotContained()
    {
        TenantNode[] full = [Node(Root, null), Node(Branch, Root), Node(Sub, Branch)];
        SubtreeContainment.Contains(full, Branch, Root).ShouldBeFalse();
    }

    [Fact]
    public void UnknownTarget_FromForeignTree_IsNotContained() =>
        SubtreeContainment.Contains(BranchSubtree, Branch, Guid.NewGuid()).ShouldBeFalse();

    [Fact]
    public void EmptyHierarchy_TargetEqualsRoot_IsNotContained() =>
        // A target absent from the hierarchy (here: empty) is never contained, even when it equals
        // root — the caller's own tenant not existing in Plans must not be a false positive.
        SubtreeContainment.Contains([], Branch, Branch).ShouldBeFalse();
}
