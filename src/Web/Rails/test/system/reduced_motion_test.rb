require "application_system_test_case"

# prefers-reduced-motion: reduce turns every animation off while the states stay visible (#262, plan
# "Motion and sound"). The pages are the ViewComponent previews of the animated components.
class ReducedMotionSystemTest < ApplicationSystemTestCase
  ANIMATED_PAGES = %w[
    /rails/view_components/state_view_component/all_states
    /rails/view_components/sprite_component/all_states
    /rails/view_components/pixel_input_component/with_errors
    /rails/view_components/toast_component/all_statuses
  ].freeze

  teardown do
    emulate_media([])
  end

  test "without reduced motion the sprites and the invalid field animate" do
    visit ANIMATED_PAGES.first
    assert_selector ".sprite-loading"

    assert_includes running_animations, "sprite-frames"

    visit "/rails/view_components/pixel_input_component/with_errors"
    assert_selector ".pixel-input-invalid"
    assert_includes animation_names, "pixel-input-blink"
  end

  test "with reduced motion emulated no CSS animation runs" do
    emulate_media([ { name: "prefers-reduced-motion", value: "reduce" } ])

    ANIMATED_PAGES.each do |path|
      visit path
      assert_selector "main *", minimum: 1

      assert evaluate_script("matchMedia('(prefers-reduced-motion: reduce)').matches"), "reduced motion not emulated on #{path}"
      assert_empty running_animations, "running animations on #{path}"
      assert_empty animation_names, "elements with an animation on #{path}"
    end
  end

  test "with reduced motion every state stays statically visible" do
    emulate_media([ { name: "prefers-reduced-motion", value: "reduce" } ])
    visit ANIMATED_PAGES.first

    StateViewComponent::STATES.each_key do |state|
      assert_selector "[data-state='#{state.to_s.dasherize}'] h2", visible: true
    end
    sprites = evaluate_script(<<~JS)
      Array.from(document.querySelectorAll(".sprite")).map((sprite) => {
        const style = getComputedStyle(sprite)
        return { image: style.backgroundImage, width: sprite.getBoundingClientRect().width }
      })
    JS
    assert_equal StateViewComponent::STATES.size, sprites.size
    sprites.each do |sprite|
      assert_match(/url\(/, sprite["image"])
      assert_operator sprite["width"], :>, 0
    end

    visit "/rails/view_components/pixel_input_component/with_errors"
    deny = "rgb(#{DesignTokens.rgb(DesignTokens.color(:dark, "deny")).join(", ")})"
    assert_includes evaluate_script("getComputedStyle(document.querySelector('.pixel-input-invalid')).boxShadow"), deny,
      "the invalid field does not rest red"
  end

  private

  def emulate_media(features)
    page.driver.browser.page.command("Emulation.setEmulatedMedia", features: features)
  end

  # Names of the CSS animations currently running in the document.
  def running_animations
    evaluate_script(<<~JS)
      document.getAnimations().filter((animation) => animation.playState === "running").map((animation) => animation.animationName)
    JS
  end

  # Computed animation-name of every element and pseudo-element that has one.
  def animation_names
    evaluate_script(<<~JS).uniq
      Array.from(document.querySelectorAll("*")).flatMap((element) =>
        [null, "::before", "::after"].map((pseudo) => getComputedStyle(element, pseudo).animationName)
      ).filter((name) => name !== "none")
    JS
  end
end
