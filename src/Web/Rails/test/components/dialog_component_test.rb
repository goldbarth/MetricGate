require "test_helper"

class DialogComponentTest < ViewComponent::TestCase
  test "renders a trigger button and a labelled native dialog" do
    render_inline(DialogComponent.new(title: "Rename tenant", trigger_label: "Rename", id: "rename").with_content("Body"))

    assert_selector "[data-controller='dialog'] > button.pixel-button[type='button'][data-action='dialog#open']" \
                    "[aria-haspopup='dialog'][aria-controls='rename']", exact_text: "Rename"
    assert_selector "dialog#rename[aria-labelledby='rename-title'][data-dialog-target='dialog']", visible: :all
    assert_selector "dialog h2#rename-title", exact_text: "Rename tenant", visible: :all
    assert_selector "dialog .pixel-dialog-body", text: "Body", visible: :all
  end

  test "the dialog wires keyboard handling and focus return to the Stimulus controller" do
    render_inline(DialogComponent.new(title: "T", trigger_label: "Open", id: "d"))

    assert_selector "dialog[data-action='keydown->dialog#keydown close->dialog#restoreFocus']", visible: :all
  end

  test "the dialog has a close button" do
    render_inline(DialogComponent.new(title: "T", trigger_label: "Open", id: "d", close_label: "Cancel"))

    assert_selector "dialog button[data-action='dialog#close']", exact_text: "Cancel", visible: :all
  end

  test "the dialog is closed until opened" do
    render_inline(DialogComponent.new(title: "T", trigger_label: "Open"))

    assert_no_selector "dialog[open]", visible: :all
  end
end
