require "test_helper"

class MeterComponentTest < ViewComponent::TestCase
  test "renders the configured number of segments and fills them by ratio" do
    render_inline(MeterComponent.new(label: "Requests", value: 42, max: 100, segments: 10))

    assert_selector ".meter-segment", count: 10
    assert_selector ".meter-segment-filled", count: 5
    assert_selector ".meter-track[aria-hidden='true']"
  end

  test "exposes the value as a meter with text" do
    render_inline(MeterComponent.new(label: "Requests", value: 42, max: 100))

    assert_selector "[role='meter'][aria-label='Requests'][aria-valuemin='0'][aria-valuemax='100'][aria-valuenow='42']"
    assert_selector "[role='meter'][aria-valuetext='42 / 100 (42 %)']"
    assert_selector ".meter-label", exact_text: "Requests"
    assert_selector ".meter-value", exact_text: "42 / 100 (42 %)"
  end

  test "the tone changes at the default thresholds of 80 % and 100 %" do
    { 79 => :allow, 80 => :warn, 99 => :warn, 100 => :deny, 130 => :deny }.each do |value, tone|
      render_inline(MeterComponent.new(label: "Requests", value: value, max: 100))

      assert_selector ".meter.meter-#{tone}[data-tone='#{tone}'][aria-valuenow='#{value}']", count: 1
    end
  end

  test "decimal values hit a threshold exactly" do
    assert_equal :warn, MeterComponent.new(label: "x", value: 0.8, max: 1.0).tone
    assert_equal :deny, MeterComponent.new(label: "x", value: 0.3, max: 0.3).tone
    assert_equal :warn, MeterComponent.new(label: "x", value: 7, max: 10, thresholds: { warn: 0.7 }).tone
  end

  test "custom thresholds and segments" do
    meter = MeterComponent.new(label: "Storage", value: 3, max: 5, segments: 5, thresholds: { warn: 0.5, deny: 0.9 })
    render_inline(meter)

    assert_equal :warn, meter.tone
    assert_selector ".meter-segment", count: 5
    assert_selector ".meter-segment-filled", count: 3

    assert_equal :deny, MeterComponent.new(label: "Storage", value: 9, max: 10, thresholds: { deny: 0.9 }).tone
    assert_equal :allow, MeterComponent.new(label: "Storage", value: 4, max: 10, thresholds: { warn: 0.5 }).tone
  end

  test "warn and deny tones add a status badge, so color is not the only cue" do
    render_inline(MeterComponent.new(label: "Requests", value: 42, max: 100))
    assert_no_selector ".status-badge"

    render_inline(MeterComponent.new(label: "Requests", value: 85, max: 100))
    assert_selector ".status-badge-warn svg + .status-badge-label", exact_text: "Near limit"

    render_inline(MeterComponent.new(label: "Requests", value: 100, max: 100))
    assert_selector ".status-badge-deny svg + .status-badge-label", exact_text: "Limit reached"
  end

  test "any usage fills a segment and overflow fills all" do
    assert_equal 0, MeterComponent.new(label: "x", value: 0, max: 100).filled_segments
    assert_equal 1, MeterComponent.new(label: "x", value: 1, max: 100).filled_segments
    assert_equal 10, MeterComponent.new(label: "x", value: 150, max: 100).filled_segments
  end

  test "rejects invalid parameters" do
    assert_raises(ArgumentError) { MeterComponent.new(label: "x", value: 1, max: 0) }
    assert_raises(ArgumentError) { MeterComponent.new(label: "x", value: -1, max: 10) }
    assert_raises(ArgumentError) { MeterComponent.new(label: "x", value: 1, max: 10, segments: 0) }
    assert_raises(ArgumentError) { MeterComponent.new(label: "x", value: 1, max: 10, thresholds: { warn: 1.2, deny: 1.0 }) }
    assert_raises(ArgumentError) { MeterComponent.new(label: "x", value: 1, max: 10, thresholds: { danger: 0.5 }) }
    assert_raises(ArgumentError) { MeterComponent.new(label: "x", value: 1, max: 10, thresholds: { warn: 0 }) }
  end
end
