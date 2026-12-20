require "test_helper"

# Root page after login: the session's subtree from a WebMock-stubbed Plans (#254), with the real
# OIDC login, session store and ServiceClient error mapping.
class SubtreePageTest < ActionDispatch::IntegrationTest
  include OidcProviderStub
  include PlansStub

  LOGIN_CODE = "authorization-code-subtree-test".freeze

  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    https!
    stub_oidc_discovery
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "a session with tenant_id renders every node of the subtree with type and parent" do
    log_in
    stub_plans_subtree(TENANT_ID)

    get root_path

    assert_response :ok
    assert_requested :get, subtree_url(TENANT_ID), times: 1
    assert_select "table[data-subtree] tbody tr", count: 3
    assert_node "00000000-0000-0000-0000-000000000001", name: "Acme", type: "Reseller", parent: "—"
    assert_node "00000000-0000-0000-0000-000000000002", name: "Beta", type: "Customer", parent: "Acme"
    assert_node "00000000-0000-0000-0000-000000000003", name: "Gamma <script>", type: "Customer", parent: "Acme"
    refute_includes response.body, "Gamma <script>", "tenant names must be HTML-escaped"
  end

  test "the page offers logout" do
    log_in
    stub_plans_subtree(TENANT_ID)

    get root_path

    assert_select "form[action='#{logout_path}'] input[name=_method][value=delete]"
  end

  test "an empty subtree renders the empty state" do
    log_in
    stub_plans_subtree(TENANT_ID, body: "[]")

    get root_path

    assert_response :ok
    assert_select "[data-state=empty]"
    assert_select "table[data-subtree]", count: 0
  end

  test "a session without tenant_id renders the forbidden state with 403 and does not call Plans" do
    log_in(tenant_id: nil)

    get root_path

    assert_response :forbidden
    assert_select "[data-state=forbidden]"
    assert_not_requested :get, %r{\A#{Regexp.escape(PLANS_URL)}/}
  end

  test "a session with a tenant_id that is not a UUID renders the forbidden state and does not call Plans" do
    log_in(tenant_id: "../plans")

    get root_path

    assert_response :forbidden
    assert_not_requested :get, %r{\A#{Regexp.escape(PLANS_URL)}/}
  end

  test "Plans 404 renders the not-found state" do
    log_in
    stub_plans_subtree(TENANT_ID, status: 404, body: { title: "Not Found", status: 404 }.to_json)

    get root_path

    assert_response :not_found
    assert_select "[data-state=not-found]"
  end

  test "Plans 503 renders the unavailable state with retry" do
    log_in
    stub_plans_subtree(TENANT_ID, status: 503, body: "")

    get root_path

    assert_response :service_unavailable
    assert_includes response.body, "temporarily unavailable"
    assert_select "a[href='/']", text: "Try again"
  end

  test "a Plans timeout renders the unavailable state" do
    log_in
    stub_request(:get, subtree_url(TENANT_ID)).to_timeout

    get root_path

    assert_response :service_unavailable
    assert_includes response.body, "temporarily unavailable"
  end

  test "Plans 403 renders the forbidden state" do
    log_in
    stub_plans_subtree(TENANT_ID, status: 403, body: "")

    get root_path

    assert_response :forbidden
    assert_select "[data-state=forbidden]"
  end

  test "Plans 401 ends the session and redirects to login" do
    log_in
    stub_plans_subtree(TENANT_ID, status: 401, body: "")

    get root_path

    assert_redirected_to login_path
  end

  test "Plans 409 renders the conflict state" do
    log_in
    stub_plans_subtree(TENANT_ID, status: 409, body: { title: "Conflict", detail: "Hierarchy is changing." }.to_json)

    get root_path

    assert_response :conflict
    assert_select "[data-state=conflict]", text: /Hierarchy is changing\./
  end

  test "Plans 422 renders the validation error state" do
    log_in
    stub_plans_subtree(TENANT_ID, status: 422, body: { title: "Invalid", detail: "Invalid tenant id" }.to_json)

    get root_path

    assert_response :unprocessable_content
    assert_select "[data-state=validation-error]"
  end

  test "an unexpected Plans response renders the unexpected state" do
    log_in
    stub_plans_subtree(TENANT_ID, body: [ { id: TENANT_ID } ].to_json)

    get root_path

    assert_response :internal_server_error
    assert_select "[data-state=unexpected]"
  end

  private

  # Real OIDC login against the stubbed Keycloak; tenant_id: nil logs in like the seeded root-admin.
  def log_in(tenant_id: TENANT_ID)
    post "/auth/openid_connect"
    location = Rack::Utils.parse_query(URI(response.location).query)
    stub_oidc_token_exchange(nonce: location.fetch("nonce"), tenant_id: tenant_id)
    get "/auth/openid_connect/callback", params: { code: LOGIN_CODE, state: location.fetch("state") }
    assert_redirected_to root_path
  end

  def assert_node(id, name:, type:, parent:)
    assert_select "tr[data-tenant-id='#{id}']" do
      assert_select "td", text: name
      assert_select "td", text: type
      assert_select "td", text: parent
    end
  end
end
