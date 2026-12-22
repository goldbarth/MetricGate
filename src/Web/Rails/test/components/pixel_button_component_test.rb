require "test_helper"

class PixelButtonComponentTest < ViewComponent::TestCase
  test "renders a button of type button by default" do
    render_inline(PixelButtonComponent.new.with_content("Save"))

    assert_selector "button.pixel-button.pixel-button-primary[type='button']", exact_text: "Save"
    assert_no_selector "button[disabled]"
  end

  test "every variant has its class" do
    PixelButtonComponent::VARIANTS.each do |variant|
      render_inline(PixelButtonComponent.new(variant: variant).with_content("x"))

      assert_selector "button.pixel-button-#{variant}"
    end
  end

  test "submit and disabled" do
    render_inline(PixelButtonComponent.new(type: :submit, disabled: true).with_content("Save"))

    assert_selector "button[type='submit'][disabled]"
  end

  test "with href it renders a link that looks like a button" do
    render_inline(PixelButtonComponent.new(href: "/retry").with_content("Try again"))

    assert_selector "a.pixel-button[href='/retry']", exact_text: "Try again"
    assert_no_selector "button"
  end

  test "passes data and aria attributes through" do
    render_inline(PixelButtonComponent.new(data: { action: "dialog#open" }, aria: { haspopup: "dialog" }).with_content("Open"))

    assert_selector "button[data-action='dialog#open'][aria-haspopup='dialog']"
  end

  test "rejects invalid parameters" do
    assert_raises(ArgumentError) { PixelButtonComponent.new(variant: :ghost) }
    assert_raises(ArgumentError) { PixelButtonComponent.new(type: :link) }
    assert_raises(ArgumentError) { PixelButtonComponent.new(href: "/", disabled: true) }
    assert_raises(ArgumentError) { PixelButtonComponent.new(class: "big") }
  end
end
