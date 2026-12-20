require "application_system_test_case"

# Header toggles for theme and scanlines, their persistence in the preference cookie and the pixel-art
# base styles in headless Chrome (#259). The login page carries the header and needs no backend.
class UiPreferencesSystemTest < ApplicationSystemTestCase
  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    @browser = page.driver.browser
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "without a cookie the page shows the dark theme with the scanline overlay" do
    visit login_path
    assert_selector "h1", text: "Sign in"

    assert html_classes.include?("theme-dark"), "html classes: #{html_classes}"
    assert html_classes.include?("scanlines"), "html classes: #{html_classes}"
    assert scanline_overlay?, "scanline overlay missing"
    assert_equal rgb(DesignTokens.color(:dark, "surface")), body_background
    assert_nil @browser.cookies[UiPreferences::COOKIE_NAME]
  end

  test "toggling scanlines off removes the overlay and persists across reload" do
    visit login_path
    click_button "Scanlines"

    assert_selector "button[aria-pressed='false']", text: "Scanlines"
    refute html_classes.include?("scanlines"), "html classes: #{html_classes}"
    refute scanline_overlay?, "scanline overlay still shown"
    assert_preference_cookie "theme=dark&scanlines=off&sound=off"

    page.refresh

    assert_selector "button[aria-pressed='false']", text: "Scanlines"
    refute html_classes.include?("scanlines"), "html classes after reload: #{html_classes}"
    refute scanline_overlay?, "scanline overlay back after reload"

    click_button "Scanlines"

    assert_selector "button[aria-pressed='true']", text: "Scanlines"
    assert scanline_overlay?, "scanline overlay not restored"
    assert_preference_cookie "theme=dark&scanlines=on&sound=off"
  end

  test "toggling the light theme switches the semantic tokens and persists across reload" do
    visit login_path
    click_button "Light theme"

    assert_selector "button[aria-pressed='true']", text: "Light theme"
    assert html_classes.include?("theme-light"), "html classes: #{html_classes}"
    refute html_classes.include?("theme-dark"), "html classes: #{html_classes}"
    assert_equal rgb(DesignTokens.color(:light, "surface")), body_background
    assert_preference_cookie "theme=light&scanlines=on&sound=off"

    page.refresh

    assert_selector "button[aria-pressed='true']", text: "Light theme"
    assert html_classes.include?("theme-light"), "html classes after reload: #{html_classes}"
    assert_equal rgb(DesignTokens.color(:light, "surface")), body_background

    click_button "Light theme"

    assert html_classes.include?("theme-dark"), "html classes: #{html_classes}"
    assert_equal rgb(DesignTokens.color(:dark, "surface")), body_background
  end

  test "rendered elements and their pseudo-elements have no border radius" do
    visit login_path
    assert_selector "button", text: "Sign in with Keycloak"

    rounded = evaluate_script(<<~JS)
      Array.from(document.querySelectorAll("*")).flatMap((element) =>
        [null, "::before", "::after"]
          .filter((pseudo) => getComputedStyle(element, pseudo).borderRadius !== "0px")
          .map((pseudo) => `${element.tagName.toLowerCase()}${pseudo || ""}: ${getComputedStyle(element, pseudo).borderRadius}`)
      )
    JS

    assert_operator evaluate_script("document.querySelectorAll('button').length"), :>=, 3
    assert_empty rounded
  end

  private

  def html_classes
    evaluate_script("Array.from(document.documentElement.classList)")
  end

  def scanline_overlay?
    evaluate_script("getComputedStyle(document.body, '::after').content") != "none"
  end

  def body_background
    evaluate_script("getComputedStyle(document.body).backgroundColor")
  end

  def rgb(hex)
    "rgb(#{DesignTokens.rgb(hex).join(", ")})"
  end

  # A plain cookie readable by the page, sent on top-level navigations only (Lax) and over HTTPS only.
  def assert_preference_cookie(expected)
    cookie = @browser.cookies[UiPreferences::COOKIE_NAME]

    assert cookie, "preference cookie not set"
    assert_equal expected, cookie.value
    assert cookie.secure?, "preference cookie is not Secure"
    assert_equal "Lax", cookie.samesite
    refute cookie.httponly?
    assert_equal "/", cookie.path
  end
end
