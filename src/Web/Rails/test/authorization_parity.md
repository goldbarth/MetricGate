# Authorization parity with `Tests.Bff`

Every authorization test case of the BFF has a Ruby counterpart with the same scenario and expected
outcome (plan Phase 3, decision 1). One row per C# case: each `[Fact]`, and each data row of a
`[Theory]` written as `Method(args)`.

- C# paths are relative to `tests/Bff/`, Ruby paths to `src/Web/Rails/`.
- The Ruby test is the name given to `test`, as Minitest reports it.
- The BFF's `AdminAuthorizationService` is one generic check (role set plus target in the caller's
  subtree). In Rails that check lives in the Pundit policies, so its rows point at the policy action
  with the same role set and target: tenant create (`TenantPolicy#create?`), tenant move on either
  end (`TenantPolicy#move?`) and plan assignment (`PlanAssignmentPolicy#create?`), all `ResellerOrAbove`.
  "Without calling Plans" maps to the policy's `assert_no_hierarchy_lookup`.
- The policy matrices use a root-admin without `tenant_id`, as in the realm seed; the row for the C#
  root-admin, which carries one, points at the Ruby test with a `tenant_id`.
- Integration rows cover feature endpoints that Rails does not have yet. Their Ruby columns read
  `Pending` with the feature issue that adds the request test and fills the row.

The mapping is complete when no row is `Pending`.
The cutover (#274) requires a complete mapping; it deletes `tests/Bff` and with it the guard's comparison with the C# files.
`test/authorization/authorization_parity_test.rb` checks that the rows match the C# cases and that
every named Ruby test exists.

| C# file | C# test | Ruby file | Ruby test |
|---|---|---|---|
| `Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs` | `Self_IsContained` | `test/authorization/subtree_containment_test.rb` | `self: reseller-a within reseller-a is true` |
| `Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs` | `DirectChild_IsContained` | `test/authorization/subtree_containment_test.rb` | `direct child: customer-a1 within reseller-a is true` |
| `Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs` | `DeepestDescendant_IsContained` | `test/authorization/subtree_containment_test.rb` | `deepest descendant: sub-a1x within reseller-a is true` |
| `Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs` | `Sibling_OutsideRoot_IsNotContained` | `test/authorization/subtree_containment_test.rb` | `sibling outside: reseller-b within reseller-a is false` |
| `Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs` | `Ancestor_IsNotContained` | `test/authorization/subtree_containment_test.rb` | `ancestor outside: root within reseller-a is false` |
| `Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs` | `UnknownTarget_FromForeignTree_IsNotContained` | `test/authorization/subtree_containment_test.rb` | `target absent from the hierarchy is not contained` |
| `Tests.Bff.Unit/Auth/SubtreeContainmentTests.cs` | `EmptyHierarchy_TargetEqualsRoot_IsNotContained` | `test/authorization/subtree_containment_test.rb` | `empty hierarchy with target equal to root is not contained` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `TargetInSubtree_WithRole_Allows` | `test/policies/plan_assignment_policy_test.rb` | `create? for reseller-admin on an in-subtree target is true` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `TargetOutsideSubtree_Denies` | `test/policies/plan_assignment_policy_test.rb` | `create? for reseller-admin on an out-of-subtree target is false` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `Reseller_CannotCreateUnderForeignParent_Denies` | `test/policies/tenant_policy_test.rb` | `create? for reseller-admin on an out-of-subtree target is false` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `Reseller_CannotMoveTenantOutsideSubtree_Denies` | `test/policies/tenant_policy_test.rb` | `move? (target is the moved tenant) for reseller-admin on an out-of-subtree target is false` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `Reseller_CannotMoveUnderForeignParent_Denies` | `test/policies/tenant_policy_test.rb` | `move? (target is the new parent) for reseller-admin on an out-of-subtree target is false` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `InsufficientRole_Denies_WithoutCallingPlans` | `test/policies/tenant_policy_test.rb` | `a role failure makes no hierarchy lookup` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `RootAdmin_Bypasses_SubtreeCheck` | `test/policies/tenant_policy_test.rb` | `root-admin with a tenant_id bypasses containment without a hierarchy lookup` |
| `Tests.Bff.Unit/Auth/AdminAuthorizationServiceTests.cs` | `MissingTenantClaim_Denies` | `test/policies/tenant_policy_test.rb` | `a session without tenant_id and without root-admin is denied every action without a lookup` |
| `Tests.Bff.Integration/PlanDefinitionAuthorizationTests.cs` | `Reseller_CreatingPlan_Returns403_AndDoesNotForward` | Pending | Pending: #268 |
| `Tests.Bff.Integration/PlanDefinitionAuthorizationTests.cs` | `Reseller_EditingPlan_Returns403_AndDoesNotForward` | Pending | Pending: #268 |
| `Tests.Bff.Integration/PlanDefinitionAuthorizationTests.cs` | `RootAdmin_CreatingPlan_ForwardsToPlans` | Pending | Pending: #268 |
| `Tests.Bff.Integration/PlanDefinitionAuthorizationTests.cs` | `RootAdmin_EditingPlan_ForwardsToPlans` | Pending | Pending: #268 |
| `Tests.Bff.Integration/TenantMoveAuthorizationTests.cs` | `Reseller_MovingTenantOutsideItsSubtree_Returns403_AndDoesNotForward` | Pending | Pending: #267 |
| `Tests.Bff.Integration/TenantMoveAuthorizationTests.cs` | `Reseller_MovingTenantUnderForeignParent_Returns403_AndDoesNotForward` | Pending | Pending: #267 |
| `Tests.Bff.Integration/TenantMoveAuthorizationTests.cs` | `Reseller_MovingWithinItsSubtree_ForwardsToPlans` | Pending | Pending: #267 |
| `Tests.Bff.Integration/PlanAssignmentAuthorizationTests.cs` | `Reseller_AssigningToForeignTenant_Returns403_AndDoesNotForward` | Pending | Pending: #269 |
| `Tests.Bff.Integration/PlanAssignmentAuthorizationTests.cs` | `Reseller_AssigningWithinItsSubtree_ForwardsToPlans` | Pending | Pending: #269 |
