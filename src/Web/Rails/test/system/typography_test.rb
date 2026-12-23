require "application_system_test_case"

# Self-hosted fonts and their use in headless Chrome (#260). Ferrum records every request the page makes,
# including requests the CSP blocks. The login page carries headline, buttons and body text and needs no
# backend.
class TypographySystemTest < ApplicationSystemTestCase
  DISPLAY_ELEMENTS = "h1, h2, h3, h4, h5, h6, label, button, input[type=button], input[type=submit], input[type=reset]".freeze
  # Content inside a display element is part of its text (for example the icon and on/off state of the
  # sound toggle, #263) and inherits the pixel font. Form controls nested in a label are not display text.
  FORM_CONTROLS = "input:not([type=button]):not([type=submit]):not([type=reset]), select, textarea".freeze

  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    @browser = page.driver.browser
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "a page load makes no request to any host other than the app origin and loads both fonts from it" do
    visit login_path
    assert_selector "h1", text: "Sign in"
    wait_for_fonts

    assert_empty external_requests, "requests to other hosts"
    font_requests = requested_urls.select { |url| URI(url).path.end_with?(".woff2") }
    refute_empty font_requests
    font_requests.each do |url|
      assert_equal app_origin, URI(url).origin
      assert_equal 200, exchange_for(url).response&.status, url
    end
    assert_equal [ "IBM Plex Mono", "Pixelify Sans" ], loaded_font_families
  end

  test "the request check detects a request to another host" do
    visit login_path
    assert_selector "h1", text: "Sign in"

    # Blocked by the CSP, but the attempt is still recorded.
    execute_script(<<~JS)
      const link = document.createElement("link")
      link.rel = "stylesheet"
      link.href = "https://fonts.example.invalid/css"
      document.head.appendChild(link)
    JS
    # idle? can already be true before Chrome reports the new request, so wait for the request itself.
    wait_until("no request to fonts.example.invalid recorded") { external_requests.any? }
    wait_for_network_idle

    assert_equal [ "https://fonts.example.invalid/css" ], external_requests
  end

  test "only headlines, labels and buttons render in the pixel font, at 16 px or larger" do
    visit login_path
    assert_selector "button", text: "Sign in with Keycloak"
    wait_for_fonts

    rendered = evaluate_script(<<~JS)
      Array.from(document.body.querySelectorAll("*")).map((element) => ({
        element: element.tagName.toLowerCase() + (element.type ? `[type=${element.type}]` : ""),
        display: element.matches(#{DISPLAY_ELEMENTS.to_json}) ||
          (element.closest(#{DISPLAY_ELEMENTS.to_json}) !== null && !element.matches(#{FORM_CONTROLS.to_json})),
        inside_display: !element.matches(#{DISPLAY_ELEMENTS.to_json}) && element.closest(#{DISPLAY_ELEMENTS.to_json}) !== null,
        family: getComputedStyle(element).fontFamily,
        size: parseFloat(getComputedStyle(element).fontSize)
      }))
    JS
    pixel, mono = rendered.partition { |style| style["family"].start_with?('"Pixelify Sans"') }

    assert_operator pixel.count { |style| style["element"] == "h1" }, :>=, 1
    assert_operator pixel.count { |style| style["element"].start_with?("button") }, :>=, 3
    # The sound toggle's icon and state text are content of their button (#263).
    assert_operator pixel.count { |style| style["inside_display"] && style["element"] == "span" }, :>=, 1
    assert_empty pixel.reject { |style| style["display"] }, "pixel font outside headlines, labels and buttons"
    assert_empty pixel.select { |style| style["size"] < 16 }, "pixel font below 16 px"
    assert_empty rendered.select { |style| style["display"] && !style["family"].start_with?('"Pixelify Sans"') }
    mono.each { |style| assert style["family"].start_with?('"IBM Plex Mono"'), "#{style["element"]}: #{style["family"]}" }
  end

  test "table cells and numbers render in the mono font with tabular figures" do
    visit login_path
    assert_selector "h1", text: "Sign in"

    execute_script(<<~JS)
      document.querySelector("main").insertAdjacentHTML("beforeend",
        `<table><thead><tr><th>Requests</th></tr></thead><tbody><tr><td id="cell">1,234,567</td></tr></tbody></table>
         <p><data id="number" value="42">42</data> <span id="inline-number">1110</span></p>`)
    JS

    %w[th #cell #number #inline-number].each do |selector|
      style = evaluate_script(<<~JS)
        ((element) => ({ numeric: getComputedStyle(element).fontVariantNumeric, family: getComputedStyle(element).fontFamily }))(document.querySelector(#{selector.to_json}))
      JS

      assert_equal "tabular-nums", style["numeric"], selector
      assert style["family"].start_with?('"IBM Plex Mono"'), "#{selector}: #{style["family"]}"
    end
  end

  private

  def app_origin
    URI(page.server.base_url).origin
  end

  def wait_for_fonts
    evaluate_async_script("const done = arguments[0]; document.fonts.ready.then(() => done(true))")
    wait_for_network_idle
  end

  # Ferrum 1.0 has Network#idle? but no wait_for_idle.
  def wait_for_network_idle
    wait_until("network not idle") { @browser.network.idle? }
  end

  # Polls the block until it is truthy and fails the test after Capybara's wait time.
  def wait_until(message, timeout: Capybara.default_max_wait_time)
    deadline = Process.clock_gettime(Process::CLOCK_MONOTONIC) + timeout
    until yield
      flunk "#{message} after #{timeout} s" if Process.clock_gettime(Process::CLOCK_MONOTONIC) > deadline
      sleep 0.05
    end
  end

  def requested_urls
    @browser.network.traffic.filter_map { |exchange| exchange.request&.url }.select { |url| url.match?(%r{\Ahttps?://}) }
  end

  def external_requests
    requested_urls.reject { |url| URI(url).origin == app_origin }
  end

  def exchange_for(url)
    @browser.network.traffic.find { |exchange| exchange.request&.url == url }
  end

  def loaded_font_families
    evaluate_script(<<~JS).uniq.sort
      Array.from(document.fonts).filter((face) => face.status === "loaded").map((face) => face.family.replaceAll('"', ""))
    JS
  end
end
