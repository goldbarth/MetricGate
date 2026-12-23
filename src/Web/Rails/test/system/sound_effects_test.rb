require "application_system_test_case"

# Sound effects, muted by default, with the mute toggle in the header (#263, plan "Motion and sound",
# decisions 8 and 9). HTMLMediaElement.prototype.play is replaced by a spy, so no audio plays in the test.
# A success state arrives as a Turbo Stream on the login page, which carries the header and needs no backend.
class SoundEffectsSystemTest < ApplicationSystemTestCase
  SOUND_TOGGLE = "button[data-preferences-target='sound']".freeze

  setup do
    @original_redis = RedisSessionStore.redis
    RedisSessionStore.redis = FakeSessionRedis.new
    @browser = page.driver.browser
  end

  teardown do
    RedisSessionStore.redis = @original_redis
  end

  test "in a fresh session a success state plays no sound" do
    visit login_path
    install_play_spy

    assert_equal "off", evaluate_script("document.documentElement.dataset.sound")
    assert_selector "button[aria-pressed='false']", text: "Sound"
    assert_text "Sound off"
    append_success_state

    assert_selector "section[data-state='success']", text: "Done"
    assert_equal [ "success" ], sound_events, "the success state did not cue its sound"
    assert_empty plays
    assert_nil @browser.cookies[UiPreferences::COOKIE_NAME]
  end

  test "after unmuting a success state plays its sound once and the preference survives reload" do
    visit login_path
    install_play_spy
    click_button "Sound"

    assert_selector "button[aria-pressed='true']", text: "Sound"
    assert_text "Sound on"
    assert_equal "theme=dark&scanlines=on&sound=on", @browser.cookies[UiPreferences::COOKIE_NAME].value
    assert_empty plays, "unmuting alone played a sound"

    append_success_state
    assert_selector "section[data-state='success']"
    assert_equal 1, plays.size
    assert_match %r{/assets/success-\h+\.wav\z}, plays.first

    page.refresh
    install_play_spy

    assert_selector "button[aria-pressed='true']", text: "Sound"
    assert_equal "on", evaluate_script("document.documentElement.dataset.sound")
    append_success_state
    assert_selector "section[data-state='success']"
    assert_equal 1, plays.size

    click_button "Sound"
    assert_selector "button[aria-pressed='false']", text: "Sound"
    append_success_state
    assert_selector "section[data-state='success']", count: 2
    assert_equal 1, plays.size, "a sound played after muting again"
    assert_equal "theme=dark&scanlines=on&sound=off", @browser.cookies[UiPreferences::COOKIE_NAME].value
  end

  test "allow and deny events play their sounds while unmuted; unknown names play nothing" do
    visit login_path
    install_play_spy

    dispatch_sound("allow")
    assert_empty plays

    click_button "Sound"
    assert_selector "button[aria-pressed='true']", text: "Sound"
    dispatch_sound("allow")
    dispatch_sound("deny")
    dispatch_sound("unknown")

    assert_equal %w[allow allow deny unknown], sound_events
    assert_equal 2, plays.size
    assert_match %r{/assets/allow-\h+\.wav\z}, plays.first
    assert_match %r{/assets/deny-\h+\.wav\z}, plays.second
  end

  test "the mute toggle is keyboard operable and announces its state" do
    visit login_path
    install_play_spy

    toggle = find("button[data-preferences-target='sound']")
    assert_equal "button", toggle["type"]
    assert_equal({ "name" => "Sound", "pressed" => "false" }, accessibility(SOUND_TOGGLE))

    execute_script("document.querySelector(\"button[data-preferences-target='scanlines']\").focus()")
    press :tab
    assert_equal "sound", evaluate_script("document.activeElement.dataset.preferencesTarget")
    assert evaluate_script("document.activeElement.matches(':focus-visible')"), "no visible focus on the toggle"

    press :enter
    assert_selector "button[data-preferences-target='sound'][aria-pressed='true']"
    assert_equal({ "name" => "Sound", "pressed" => "true" }, accessibility(SOUND_TOGGLE))
    assert_text "Sound on"

    press :space
    assert_selector "button[data-preferences-target='sound'][aria-pressed='false']"
    assert_text "Sound off"
    assert_empty plays
  end

  private

  # Records the source of every play() call instead of playing it, and every "sound:play" event that
  # reached the document (after the sound controller on <body> handled it).
  def install_play_spy
    execute_script(<<~JS)
      window.playedSounds = []
      window.soundEvents = []
      document.addEventListener("sound:play", (event) => window.soundEvents.push(event.detail.name))
      HTMLMediaElement.prototype.play = function () {
        window.playedSounds.push(this.src)
        return Promise.resolve()
      }
    JS
  end

  def plays
    evaluate_script("window.playedSounds")
  end

  def sound_events
    evaluate_script("window.soundEvents")
  end

  # Appends the server-rendered success state to the toast region, as a Turbo Stream response would, and
  # waits until its sound cue has been handled.
  def append_success_state
    cued = sound_events.size
    html = ApplicationController.render(StateViewComponent.new(state: :success, heading_level: 2), layout: false)
    stream = %(<turbo-stream action="append" target="#{ToastComponent::REGION_ID}"><template>#{html}</template></turbo-stream>)
    execute_script("Turbo.renderStreamMessage(arguments[0])", stream)
    page.document.synchronize do
      raise Capybara::ExpectationNotMet, "success state not cued" unless sound_events.size == cued + 1
    end
  end

  def dispatch_sound(name)
    execute_script(<<~JS, name)
      document.querySelector("main").dispatchEvent(new CustomEvent("sound:play", { bubbles: true, detail: { name: arguments[0] } }))
    JS
  end

  def press(*keys)
    page.active_element.send_keys(*keys)
  end

  # Name and pressed state from Chrome's accessibility tree, as a screen reader announces them. The element
  # is looked up through the DevTools protocol, so no driver internals are needed.
  def accessibility(selector)
    object_id = @browser.page.command("Runtime.evaluate", expression: "document.querySelector(#{selector.to_json})")
      .dig("result", "objectId") or flunk "no element for #{selector}"
    node = @browser.page.command("Accessibility.getPartialAXTree", objectId: object_id, fetchRelatives: false)
      .fetch("nodes").first
    pressed = node.fetch("properties", []).find { |property| property["name"] == "pressed" }
    { "name" => node.dig("name", "value"), "pressed" => pressed&.dig("value", "value").to_s }
  end
end
