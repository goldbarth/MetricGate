require "test_helper"

class StatusBadgeComponentTest < ViewComponent::TestCase
  StatusBadgeComponent::STATUSES.each do |status, (label, icon)|
    test "the #{status} status renders an icon element and its text" do
      render_inline(StatusBadgeComponent.new(status: status))

      assert_selector ".status-badge.status-badge-#{status}[data-status='#{status}']", count: 1
      assert_selector ".status-badge svg.status-badge-icon[data-icon='#{icon}'][aria-hidden='true'] path[d]", count: 1
      assert_selector ".status-badge .status-badge-label", exact_text: label
    end
  end

  test "each status has its own icon" do
    icons = StatusBadgeComponent::STATUSES.values.map(&:last)

    assert_equal icons.uniq, icons
    icons.each { |icon| assert_predicate StatusBadgeComponent.icon_path(icon), :present? }
  end

  test "the icon is a crisp pixel grid in the text color" do
    render_inline(StatusBadgeComponent.new(status: :allow))

    assert_selector "svg[shape-rendering='crispEdges'][fill='currentColor'][focusable='false']"
  end

  test "a custom label replaces the text but keeps the icon" do
    render_inline(StatusBadgeComponent.new(status: :deny, label: "BLOCKED"))

    assert_selector "svg[data-icon='cross']"
    assert_selector ".status-badge-label", exact_text: "BLOCKED"
  end

  test "a blank label falls back to the default text" do
    render_inline(StatusBadgeComponent.new(status: :warn, label: ""))

    assert_selector ".status-badge-label", exact_text: "Warning"
  end

  test "an unknown status raises" do
    assert_raises(ArgumentError) { StatusBadgeComponent.new(status: :maybe) }
  end
end
