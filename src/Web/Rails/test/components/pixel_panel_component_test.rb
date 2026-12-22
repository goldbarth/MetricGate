require "test_helper"

class PixelPanelComponentTest < ViewComponent::TestCase
  test "a titled panel is a section labelled by its heading" do
    render_inline(PixelPanelComponent.new(title: "Tenant", id: "tenant-panel").with_content("Acme"))

    assert_selector "section.pixel-panel.pixel-panel-raised#tenant-panel[aria-labelledby='tenant-panel-title']", text: "Acme"
    assert_selector "h2.pixel-panel-title#tenant-panel-title", exact_text: "Tenant"
  end

  test "without a title there is no heading and no label" do
    render_inline(PixelPanelComponent.new(variant: :sunken, tag: :div).with_content("Body"))

    assert_selector "div.pixel-panel.pixel-panel-sunken", exact_text: "Body"
    assert_no_selector "h2"
    assert_no_selector "[aria-labelledby]"
  end

  test "the heading level is configurable" do
    render_inline(PixelPanelComponent.new(title: "Plans", heading_level: 3).with_content("x"))

    assert_selector "h3", exact_text: "Plans"
  end

  test "content is escaped" do
    render_inline(PixelPanelComponent.new.with_content("<b>bold</b>"))

    assert_no_selector "b"
  end

  test "rejects invalid parameters" do
    assert_raises(ArgumentError) { PixelPanelComponent.new(variant: :glass) }
    assert_raises(ArgumentError) { PixelPanelComponent.new(tag: :script) }
    assert_raises(ArgumentError) { PixelPanelComponent.new(title: "x", heading_level: 7) }
  end
end
