require "test_helper"

# Plans client for the probe below: mutations the feature controllers (Phase 5) will send.
class AuthorizationProbePlansClient < PlansClient
  def move_tenant(id, new_parent_id)
    patch("/internal/tenants/#{id}/parent", body: { newParentId: new_parent_id }.to_json, headers: json)
  end

  def assign_plan(tenant_id, plan_id)
    post("/internal/tenants/#{tenant_id}/plan", body: { planId: plan_id }.to_json, headers: json)
  end

  private

  def json = { "Content-Type" => "application/json" }
end

# A controller shaped like the Phase 5 feature controllers: authorize, then call Plans. Routed only in
# this test, so it is not part of the application.
class AuthorizationProbeController < ApplicationController
  def move
    authorize TenantPolicy::Target.new(id: params[:id], parent_id: params[:parent_id]), :move?
    plans.move_tenant(params[:id], params[:parent_id])
    head :no_content
  end

  def assign_plan
    authorize PlanAssignmentPolicy::Target.new(tenant_id: params[:id]), :create?
    plans.assign_plan(params[:id], params[:plan_id])
    head :no_content
  end

  # Forgets to authorize.
  def unauthorized
    head :ok
  end

  private

  def plans = AuthorizationProbePlansClient.default
end

# Enforcement through Pundit with the real OIDC login, session store and ApplicationController (#257):
# a denied mutation is a 403 and sends nothing to the action's Plans endpoint; an action without
# authorize fails.
class AuthorizationEnforcementTest < ActionDispatch::IntegrationTest
  include OidcProviderStub
  include OidcLogin
  include PlansStub

  OWN_ROOT = TENANT_ID
  OWN_CHILD = "00000000-0000-0000-0000-000000000002".freeze
  FOREIGN = "00000000-0000-0000-0000-000000000009".freeze

  with_routing do |routes|
    routes.draw do
      get "login" => "sessions#new", as: :login
      get "auth/openid_connect/callback" => "sessions#create"
      root "home#show"
      patch "probe/tenants/:id/parent" => "authorization_probe#move", as: :probe_move
      post "probe/tenants/:id/plan" => "authorization_probe#assign_plan", as: :probe_assign_plan
      get "probe/unauthorized" => "authorization_probe#unauthorized", as: :probe_unauthorized
    end
  end

  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    https!
    stub_oidc_discovery
    stub_request(:patch, %r{\A#{Regexp.escape(PLANS_URL)}/internal/tenants/[^/]+/parent\z}).to_return(status: 204)
    stub_request(:post, %r{\A#{Regexp.escape(PLANS_URL)}/internal/tenants/[^/]+/plan\z}).to_return(status: 204)
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "moving a foreign tenant returns 403 and sends no move to Plans" do
    log_in
    stub_plans_subtree(OWN_ROOT)

    patch probe_move_path(FOREIGN), params: { parent_id: OWN_CHILD }

    assert_response :forbidden
    assert_select "[data-state=forbidden]"
    assert_requested :get, subtree_url(OWN_ROOT), times: 1
    assert_not_requested :patch, move_url(FOREIGN)
  end

  test "moving an own tenant under a foreign parent returns 403 and sends no move to Plans" do
    log_in
    stub_plans_subtree(OWN_ROOT)

    patch probe_move_path(OWN_CHILD), params: { parent_id: FOREIGN }

    assert_response :forbidden
    assert_not_requested :patch, move_url(OWN_CHILD)
  end

  test "assigning a plan to a foreign tenant returns 403 and sends no assignment to Plans" do
    log_in
    stub_plans_subtree(OWN_ROOT)

    post probe_assign_plan_path(FOREIGN), params: { plan_id: "plan-1" }

    assert_response :forbidden
    assert_not_requested :post, assignment_url(FOREIGN)
  end

  test "moving an own tenant under an own parent is allowed and reaches Plans" do
    log_in
    stub_plans_subtree(OWN_ROOT)

    patch probe_move_path(OWN_CHILD), params: { parent_id: OWN_ROOT }

    assert_response :no_content
    assert_requested :patch, move_url(OWN_CHILD), times: 1
  end

  test "a role below the action's gate returns 403 without any Plans request" do
    log_in(roles: %w[customer-admin])

    post probe_assign_plan_path(OWN_CHILD), params: { plan_id: "plan-1" }

    assert_response :forbidden
    assert_not_requested :any, %r{\A#{Regexp.escape(PLANS_URL)}/}
  end

  test "a session without tenant_id and without root-admin returns 403 without any Plans request" do
    log_in(tenant_id: nil)

    patch probe_move_path(OWN_CHILD), params: { parent_id: OWN_ROOT }

    assert_response :forbidden
    assert_not_requested :any, %r{\A#{Regexp.escape(PLANS_URL)}/}
  end

  test "root-admin bypasses containment without a hierarchy lookup" do
    log_in(tenant_id: nil, roles: %w[root-admin])

    patch probe_move_path(FOREIGN), params: { parent_id: OWN_CHILD }

    assert_response :no_content
    assert_requested :patch, move_url(FOREIGN), times: 1
    assert_not_requested :get, %r{\A#{Regexp.escape(PLANS_URL)}/internal/tenants/[^/]+/subtree\z}
  end

  test "an action without authorize fails with Pundit::AuthorizationNotPerformedError" do
    log_in

    assert_raises(Pundit::AuthorizationNotPerformedError) { get probe_unauthorized_path }
  end

  private

  def move_url(id) = "#{PLANS_URL}/internal/tenants/#{id}/parent"

  def assignment_url(id) = "#{PLANS_URL}/internal/tenants/#{id}/plan"
end
