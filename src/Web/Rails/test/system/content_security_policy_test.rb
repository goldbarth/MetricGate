require "application_system_test_case"

# Login, Turbo navigation and logout in headless Chrome with the CSP enforced (#264).
# Server-side OIDC calls are stubbed with WebMock (OidcProviderStub). Ferrum intercepts the browser's
# requests to Keycloak and answers them the way Keycloak would: the authorization request redirects to
# the callback, the end-session request to the app. The redirects still pass the CSP form-action check.
class ContentSecurityPolicySystemTest < ApplicationSystemTestCase
  include OidcProviderStub
  include PlansStub

  CODE = "authorization-code-system-test".freeze
  CSP_MESSAGE = /Content.Security.Policy/i

  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    stub_oidc_discovery
    stub_request(:post, REVOCATION_ENDPOINT).to_return(status: 200)
    # The root page lists the subtree from Plans (#254).
    stub_plans_subtree(TENANT_ID)

    @browser = page.driver.browser
    @keycloak_requests = []
    @interception = @browser.on(:request) { |request| answer_as_keycloak(request) }
    @browser.console.clear
  end

  teardown do
    @browser.off(:request, @interception) if @interception
    RedisSessionStore.redis = @original_redis
  end

  test "login, Turbo navigation and logout work with the CSP enforced and log no CSP violation" do
    visit login_path
    assert_selector "h1", text: "Sign in"
    assert_scripts_loaded

    click_button "Sign in with Keycloak"

    assert_selector "dd", text: SUBJECT
    assert_selector "dd", text: "reseller-admin"
    assert_equal 1, @keycloak_requests.count { |url| url.start_with?(AUTHORIZATION_ENDPOINT) }
    assert_scripts_loaded

    # Turbo Drive visits: the page is not reloaded, so the marker survives.
    execute_script("window.cspTestMarker = 'kept'")
    execute_script("Turbo.visit('#{login_path}')")
    assert_selector "h1", text: "Sign in"
    execute_script("Turbo.visit('#{root_path}')")
    assert_selector "dd", text: SUBJECT
    assert_equal "kept", evaluate_script("window.cspTestMarker"), "Turbo navigation fell back to a full page load"

    click_button "Log out"

    assert_selector "h1", text: "Sign in"
    assert_equal 1, @keycloak_requests.count { |url| url.start_with?(END_SESSION_ENDPOINT) }
    assert_no_csp_violations
    assert_empty console_errors, "console errors: #{console_errors.map(&:text)}"
  end

  test "the violation check detects a blocked inline script" do
    visit login_path
    assert_selector "h1", text: "Sign in"

    # A script element without the nonce, as an injected inline script would be.
    execute_script(<<~JS)
      const script = document.createElement("script")
      script.textContent = "window.cspTestInjected = true"
      document.body.appendChild(script)
    JS

    assert_nil evaluate_script("window.cspTestInjected"), "inline script without nonce ran"
    assert wait_for_csp_violation, "no CSP violation logged for the inline script"
  end

  private

  def answer_as_keycloak(request)
    return unless request.url.start_with?(ISSUER)

    @keycloak_requests << request.url
    if request.url.start_with?(AUTHORIZATION_ENDPOINT)
      query = Rack::Utils.parse_query(URI(request.url).query)
      stub_oidc_token_exchange(nonce: query.fetch("nonce"))
      redirect(request, "#{page.server.base_url}/auth/openid_connect/callback?" +
        { code: CODE, state: query.fetch("state") }.to_query)
    elsif request.url.start_with?(END_SESSION_ENDPOINT)
      redirect(request, "#{page.server.base_url}/")
    else
      request.respond(responseCode: 404, body: "")
    end
  end

  def redirect(request, location)
    request.respond(responseCode: 302, responseHeaders: { "Location" => location }, body: "")
  end

  # Turbo and Stimulus come from the importmap; a blocked importmap or module script leaves them undefined.
  def assert_scripts_loaded
    assert_equal "object", evaluate_script("typeof window.Turbo")
    assert_equal "object", evaluate_script("typeof window.Stimulus")
  end

  def csp_violations
    @browser.console.select { |message| message.text.match?(CSP_MESSAGE) }
  end

  def console_errors
    @browser.console.select(&:error?)
  end

  def assert_no_csp_violations
    assert_empty csp_violations, "CSP violations: #{csp_violations.map(&:text)}"
  end

  def wait_for_csp_violation
    Timeout.timeout(Capybara.default_max_wait_time) do
      sleep 0.05 while csp_violations.empty?
      true
    end
  rescue Timeout::Error
    false
  end
end
