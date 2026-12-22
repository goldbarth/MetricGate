require "application_system_test_case"

# Keyboard-only operation of PixelButton, PixelInput and Dialog with a visible pixel focus outline (#262,
# plan "Accessibility"). The pages are the components' ViewComponent previews, which Lookbook shows in
# development; in the test environment ViewComponent serves them under /rails/view_components.
class ComponentKeyboardSystemTest < ApplicationSystemTestCase
  test "Tab reaches each PixelButton and shows the focus outline; Enter and Space operate it" do
    visit "/rails/view_components/pixel_button_component/variants"
    assert_selector "button.pixel-button", count: PixelButtonComponent::VARIANTS.size

    PixelButtonComponent::VARIANTS.each do |variant|
      press :tab

      assert_equal "pixel-button pixel-button-#{variant}", active_element_attribute("className")
      assert_focus_outline
    end

    visit "/rails/view_components/dialog_component/default"
    press :tab
    assert_equal "Show details", active_element_text
    press :space
    assert_selector "dialog[open]"
  end

  test "Tab reaches PixelInput, shows the focus outline and typing fills it" do
    visit "/rails/view_components/pixel_input_component/with_errors"

    press :tab

    assert_equal "field-name", active_element_attribute("id")
    assert_focus_outline
    press "Acme"
    assert_equal "Acme", find_field("Tenant name").value
    assert_equal "field-name-hint field-name-error", find_field("Tenant name")["aria-describedby"]
  end

  test "the Dialog opens with the keyboard, traps the focus and closes on Escape" do
    visit "/rails/view_components/dialog_component/with_form"
    assert_selector "button", text: "Rename"

    press :tab
    assert_equal "Rename", active_element_text
    assert_focus_outline
    press :enter

    assert_selector "dialog#rename-dialog[open]"
    assert inside_dialog?, "focus did not move into the dialog"
    assert_equal "rename-name", active_element_attribute("id")
    assert_focus_outline

    press "Beta"
    assert_equal "Beta", find_field("New name").value

    # Input, Save and Close are the dialog's focusable elements: Tab cycles through them and wraps.
    focused = 6.times.map do
      press :tab
      assert inside_dialog?, "Tab moved the focus out of the dialog"
      assert_focus_outline
      active_element_text.presence || active_element_attribute("id")
    end
    assert_equal %w[Save Close rename-name Save Close rename-name], focused

    press [ :shift, :tab ]
    assert_equal "Close", active_element_text, "Shift+Tab from the first element wraps to the last"

    press :escape

    assert_no_selector "dialog[open]"
    assert_equal "Rename", active_element_text, "focus did not return to the trigger"
  end

  test "the Dialog's close button closes it with Enter" do
    visit "/rails/view_components/dialog_component/with_form"

    press :tab
    press :enter
    assert_selector "dialog[open]"
    press :tab
    press :tab
    assert_equal "Close", active_element_text
    press :enter

    assert_no_selector "dialog[open]"
    assert_equal "Rename", active_element_text
  end

  private

  # Keys go to the focused element (the body before the first Tab), as a keyboard user would type them.
  def press(*keys)
    page.active_element.send_keys(*keys)
  end

  def active_element_attribute(name)
    evaluate_script("document.activeElement[#{name.to_json}]")
  end

  def active_element_text
    evaluate_script("document.activeElement.tagName === 'INPUT' ? '' : document.activeElement.textContent.trim()")
  end

  def inside_dialog?
    evaluate_script("Boolean(document.activeElement.closest('dialog[open]'))")
  end

  # The pixel focus ring: a solid outline one --pixel (4 px) wide in the focus token color.
  def assert_focus_outline
    style = evaluate_script(<<~JS)
      (() => {
        const element = document.activeElement
        const style = getComputedStyle(element)
        return { visible: element.matches(":focus-visible"), style: style.outlineStyle, width: style.outlineWidth, color: style.outlineColor }
      })()
    JS

    assert style["visible"], "the focused element does not match :focus-visible"
    assert_equal "solid", style["style"]
    assert_equal "4px", style["width"]
    assert_equal "rgb(#{DesignTokens.rgb(DesignTokens.color(:dark, "focus")).join(", ")})", style["color"]
  end
end
