# Segmented HP/XP bar (#262; plan "Metaphors per area": quota as a segmented bar with a color change at
# 80 % and 100 %).
#
# The number of segments and the thresholds are parameters. thresholds maps a tone to the fill ratio
# from which it applies: below warn the bar is allow, from warn it is warn, from deny it is deny.
# The value is always shown as text, and the warn and deny tones add a status badge, so the color is
# never the only cue.
class MeterComponent < ViewComponent::Base
  DEFAULT_THRESHOLDS = { warn: 0.8, deny: 1.0 }.freeze
  TONE_LABELS = { warn: "Near limit", deny: "Limit reached" }.freeze

  attr_reader :value, :max, :segments, :tone

  def initialize(value:, max:, label:, segments: 10, thresholds: DEFAULT_THRESHOLDS)
    raise ArgumentError, "max must be positive" unless max.is_a?(Numeric) && max.positive?
    raise ArgumentError, "value must not be negative" unless value.is_a?(Numeric) && !value.negative?
    raise ArgumentError, "segments must be a positive integer" unless segments.is_a?(Integer) && segments.positive?

    @value = value
    @max = max
    @label = label
    @segments = segments
    @thresholds = validated_thresholds(thresholds)
    @tone = tone_for(ratio)
  end

  # Exact ratio, so 80 of 100 hits an 0.8 threshold without rounding errors.
  def ratio
    value.rationalize / max.rationalize
  end

  # Any usage above zero fills at least one segment; the bar never overflows.
  def filled_segments
    (ratio * segments).ceil.clamp(0, segments)
  end

  def percent
    (ratio * 100).round
  end

  def tone_label
    TONE_LABELS[tone]
  end

  def value_text
    "#{value} / #{max} (#{percent} %)"
  end

  private

  def validated_thresholds(thresholds)
    thresholds = DEFAULT_THRESHOLDS.merge(thresholds.to_h.symbolize_keys)
    unknown = thresholds.keys - DEFAULT_THRESHOLDS.keys
    raise ArgumentError, "unknown thresholds #{unknown.inspect}" if unknown.any?
    raise ArgumentError, "thresholds must be positive numbers" unless thresholds.values.all? { |t| t.is_a?(Numeric) && t.positive? }
    raise ArgumentError, "the warn threshold must not exceed the deny threshold" if thresholds[:warn] > thresholds[:deny]

    # rationalize, not to_r: 0.8.to_r is the binary float, slightly above 4/5.
    thresholds.transform_values(&:rationalize)
  end

  def tone_for(ratio)
    if ratio >= @thresholds[:deny] then :deny
    elsif ratio >= @thresholds[:warn] then :warn
    else :allow
    end
  end
end
