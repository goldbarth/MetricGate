require "test_helper"

# The server renders the theme and scanline classes from the plain preference cookie on the first
# response, so the page never flashes the wrong theme (#259, plan decision 9).
class UiPreferencesRequestTest < ActionDispatch::IntegrationTest
  include TokenRefreshHelpers
  include PlansStub

  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    https!
    stub_oidc_discovery
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "without the cookie the first response has the dark theme, scanlines on and sound off" do
    get login_path

    assert_response :ok
    assert_select "html.theme-dark.scanlines[data-sound='off']", count: 1
    assert_select "html.theme-light", count: 0
    assert_select "button[data-preferences-target='theme'][aria-pressed='false']", text: "Light theme"
    assert_select "button[data-preferences-target='scanlines'][aria-pressed='true']", text: "Scanlines"
    assert_select "button[data-preferences-target='sound'][aria-pressed='false']", text: /\A\s*Sound\s+on\s*off\s*\z/
  end

  # #263: the mute toggle shows the stored state on the first response; the sources are digested assets.
  test "with sound on in the cookie the first response renders the unmuted toggle" do
    cookies[UiPreferences::COOKIE_NAME] = "theme=dark&scanlines=on&sound=on"

    get login_path

    assert_response :ok
    assert_select "html[data-sound='on']", count: 1
    assert_select "button[data-preferences-target='sound'][aria-pressed='true']", count: 1
    assert_select "button[data-preferences-target='sound'] svg[aria-hidden='true']", count: 1
    assert_select "button[data-preferences-target='sound'] span[aria-hidden='true']", count: 2
  end

  test "the body wires the sound controller with the digested sound sources" do
    get login_path

    body = css_select("body[data-controller='sound'][data-action='sound:play->sound#play']").first
    assert body, "body does not carry the sound controller"
    sources = JSON.parse(body["data-sound-sources-value"])
    assert_equal ApplicationHelper::SOUND_EFFECTS, sources.keys
    sources.each do |name, path|
      assert_match %r{\A/assets/#{name}-\h+\.wav\z}, path
    end
  end

  test "with the light theme in the cookie the first response has the light theme class" do
    cookies[UiPreferences::COOKIE_NAME] = "theme=light&scanlines=on&sound=off"

    get login_path

    assert_select "html.theme-light.scanlines", count: 1
    assert_select "html.theme-dark", count: 0
    assert_select "button[data-preferences-target='theme'][aria-pressed='true']"
  end

  test "with scanlines off in the cookie the first response has no scanline class" do
    cookies[UiPreferences::COOKIE_NAME] = "theme=dark&scanlines=off&sound=off"

    get login_path

    assert_select "html.theme-dark", count: 1
    assert_select "html.scanlines", count: 0
    assert_select "button[data-preferences-target='scanlines'][aria-pressed='false']"
  end

  test "an invalid cookie renders the defaults" do
    cookies[UiPreferences::COOKIE_NAME] = "theme=evil\"&scanlines=maybe"

    get login_path

    assert_response :ok
    assert_select "html.theme-dark.scanlines", count: 1
    refute_includes response.body, "evil"
  end

  test "authenticated pages render the theme from the cookie as well" do
    log_in_via_oidc
    stub_plans_subtree(TENANT_ID)
    cookies[UiPreferences::COOKIE_NAME] = "theme=light&scanlines=off&sound=off"

    get root_path

    assert_response :ok
    assert_select "html.theme-light", count: 1
    assert_select "html.scanlines", count: 0
  end

  test "the server neither sets the preference cookie nor stores the preferences in the session" do
    cookies[UiPreferences::COOKIE_NAME] = "theme=light&scanlines=off&sound=off"
    log_in_via_oidc
    stub_plans_subtree(TENANT_ID)

    get root_path

    assert_response :ok
    assert_not_nil RedisSessionStore.redis.get(session_redis_key), "no session stored"
    refute_match(/#{UiPreferences::COOKIE_NAME}/o, Array(response.headers["Set-Cookie"]).join("\n"))
    stored = RedisSessionStore.redis.get(session_redis_key).to_s
    refute_includes stored, "theme"
    refute_includes stored, "scanlines"
  end
end
