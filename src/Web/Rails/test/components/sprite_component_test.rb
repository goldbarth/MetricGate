require "test_helper"

class SpriteComponentTest < ViewComponent::TestCase
  test "a sprite without alt text and without decorative raises" do
    error = assert_raises(ArgumentError) { SpriteComponent.new(state: :loading) }

    assert_match(/alt text or decorative: true/, error.message)
  end

  test "blank alt text counts as missing" do
    assert_raises(ArgumentError) { SpriteComponent.new(state: :loading, alt: " ") }
  end

  test "a decorative sprite with alt text raises" do
    assert_raises(ArgumentError) { SpriteComponent.new(state: :loading, alt: "Running guardian", decorative: true) }
  end

  test "a sprite with alt text is an image named by the alt text" do
    render_inline(SpriteComponent.new(state: :not_found, alt: "Empty map"))

    assert_selector "span.sprite.sprite-not-found.sprite-scale-2[role='img'][aria-label='Empty map']"
    assert_no_selector "[aria-hidden]"
  end

  test "a decorative sprite is hidden from assistive technology" do
    render_inline(SpriteComponent.new(state: :empty, decorative: true))

    assert_selector "span.sprite.sprite-empty[aria-hidden='true']"
    assert_no_selector "[role]"
    assert_no_selector "[aria-label]"
  end

  test "every state maps to its sprite sheet class" do
    SpriteComponent::STATES.each do |state|
      render_inline(SpriteComponent.new(state: state, decorative: true))

      assert_selector ".sprite.sprite-#{state.to_s.dasherize}[data-sprite='#{state}']"
    end
  end

  test "the scale is an integer factor from 1 to 4" do
    render_inline(SpriteComponent.new(state: :conflict, decorative: true, scale: 4))
    assert_selector ".sprite-scale-4"

    [ 0, 5, 1.5, "2" ].each do |scale|
      assert_raises(ArgumentError, "scale #{scale.inspect}") { SpriteComponent.new(state: :conflict, decorative: true, scale: scale) }
    end
  end

  test "an unknown state raises" do
    assert_raises(ArgumentError) { SpriteComponent.new(state: :dragon, alt: "Dragon") }
  end
end
