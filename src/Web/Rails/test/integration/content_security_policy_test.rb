require "test_helper"

# Content Security Policy with per-request nonces and no secrets in the HTML (#264).
class ContentSecurityPolicyTest < ActionDispatch::IntegrationTest
  include TokenRefreshHelpers
  include SecretLeakAssertions
  include PlansStub

  CLIENT_SECRET = "test-client-secret-#{SecureRandom.hex(8)}".freeze
  NONCE = /\A'nonce-([A-Za-z0-9+\/]{22}==)'\z/

  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    @original_client_secret = Rails.configuration.x.oidc.client_secret
    Rails.configuration.x.oidc.client_secret = CLIENT_SECRET
    https!
    stub_oidc_discovery
    # The root page lists the subtree from Plans (#254).
    stub_plans_subtree(TENANT_ID)
  end

  teardown do
    Rails.configuration.x.oidc.client_secret = @original_client_secret
    RedisSessionStore.redis = @original_redis
  end

  test "HTML responses carry a script-src with a nonce and without unsafe-inline or unsafe-eval" do
    each_html_page do |path|
      script_src = csp_directives.fetch("script-src")

      assert_equal "'self'", script_src.first, path
      assert_equal 1, script_src.count { |source| source.match?(NONCE) }, "#{path}: script-src #{script_src}"
      assert_equal 2, script_src.size, "#{path}: script-src allows more than self and the nonce: #{script_src}"
      refute_includes script_src, "'unsafe-inline'", path
      refute_includes script_src, "'unsafe-eval'", path
    end
  end

  test "the other directives restrict content to the same origin" do
    each_html_page do |path|
      directives = csp_directives

      assert_equal [ "'self'" ], directives.fetch("default-src"), path
      assert_equal "'self'", directives.fetch("style-src").first, path
      assert_match NONCE, directives.fetch("style-src").second, path
      assert_equal 2, directives.fetch("style-src").size, path
      %w[img-src font-src connect-src base-uri].each do |name|
        assert_equal [ "'self'" ], directives.fetch(name), "#{path}: #{name}"
      end
      assert_equal [ "'none'" ], directives.fetch("object-src"), path
      assert_equal [ "'none'" ], directives.fetch("frame-ancestors"), path
      assert_equal [ "'self'", "http://keycloak:8080" ], directives.fetch("form-action"), path
      refute_match(/unsafe-inline|unsafe-eval/, response.headers["Content-Security-Policy"], path)
    end
  end

  test "form-action follows the configured Keycloak issuer" do
    original_issuer = Rails.configuration.x.oidc.issuer
    Rails.configuration.x.oidc.issuer = "https://sso.example.com/realms/metricgate"

    get login_path

    assert_equal [ "'self'", "https://sso.example.com" ], csp_directives.fetch("form-action")
  ensure
    Rails.configuration.x.oidc.issuer = original_issuer
  end

  test "the importmap and every script tag carry the header nonce" do
    each_html_page do |path|
      nonce = header_nonce

      assert_select "script[type='importmap'][nonce=?]", nonce, { count: 1 }, "#{path}: importmap without the header nonce"
      assert_select "script[type='module'][nonce=?]", nonce, { minimum: 1 }, path
      assert_select "link[rel='modulepreload']", minimum: 1 do |links|
        links.each { |link| assert_equal nonce, link["nonce"], "#{path}: #{link["href"]}" }
      end
      assert_select "script" do |scripts|
        scripts.each { |script| assert_equal nonce, script["nonce"], "#{path}: script without the header nonce" }
      end
      # Turbo reads the nonce from this meta tag for the scripts and styles it creates.
      assert_select "meta[name='csp-nonce'][content=?]", nonce, { count: 1 }, path
    end
  end

  test "each request gets a new nonce" do
    nonces = Array.new(3) do
      get login_path
      header_nonce
    end

    assert_equal 3, nonces.uniq.size, "nonce repeated across requests: #{nonces}"
  end

  test "the nonce is not the session ID" do
    log_in_via_oidc
    get root_path

    refute_includes header_nonce, cookies[SESSION_COOKIE].to_s
    refute_includes response.body, cookies[SESSION_COOKIE].to_s
  end

  test "rendered HTML of authenticated pages contains no token or configured secret" do
    tokens = log_in_via_oidc
    session_id = cookies[SESSION_COOKIE]

    [ root_path, login_path ].each do |path|
      get path
      assert_response :ok
      assert_includes response.body, SUBJECT if path == root_path
      assert_no_secrets_in(response.body, tokens: tokens, extra: { "session ID" => session_id })
    end
  end

  test "the login and login error pages contain no configured secret" do
    get login_path
    assert_no_secrets_in(response.body)

    post "/auth/openid_connect"
    state = Rack::Utils.parse_query(URI(response.location).query).fetch("state")
    get "/auth/openid_connect/callback", params: { error: "access_denied", state: state }
    assert_response :unauthorized
    assert_no_secrets_in(response.body)
  end

  test "the secret check detects a rendered secret" do
    html = "<div data-controller=\"x\" data-x-key-value=\"#{CLIENT_SECRET}\"></div>"

    error = assert_raises(Minitest::Assertion) { assert_no_secrets_in(html) }
    assert_includes error.message, "OIDC client secret"
  end

  private

  # Requests the HTML pages a visitor reaches without a backend: login, home (logged in) and the login error page.
  def each_html_page
    get login_path
    assert_response :ok
    yield login_path

    log_in_via_oidc
    get root_path
    assert_response :ok
    yield root_path

    post "/auth/openid_connect"
    state = Rack::Utils.parse_query(URI(response.location).query).fetch("state")
    get "/auth/openid_connect/callback", params: { error: "access_denied", state: state }
    assert_response :unauthorized
    yield "login error page"
  end

  def csp_directives
    header = response.headers["Content-Security-Policy"]
    assert header.present?, "response has no Content-Security-Policy header"
    assert_nil response.headers["Content-Security-Policy-Report-Only"], "policy is report-only"

    header.split(";").map(&:split).reject(&:empty?).to_h { |name, *sources| [ name, sources ] }
  end

  def header_nonce
    nonces = csp_directives.fetch("script-src").filter_map { |source| source[NONCE, 1] }
    assert_equal 1, nonces.size, "script-src has no single nonce"
    nonces.first
  end
end
