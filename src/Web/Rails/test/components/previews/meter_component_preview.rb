# Lookbook previews of MeterComponent (#262).
class MeterComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Below the warn threshold
  def below_warn
    render(MeterComponent.new(label: "Requests", value: 42, max: 100))
  end

  # @label From the warn threshold (80 %)
  def at_warn
    render(MeterComponent.new(label: "Requests", value: 80, max: 100))
  end

  # @label At the deny threshold (100 %)
  def at_deny
    render(MeterComponent.new(label: "Requests", value: 100, max: 100))
  end

  # @label Custom segments and thresholds
  def custom_thresholds
    render(MeterComponent.new(label: "Storage", value: 3, max: 5, segments: 5, thresholds: { warn: 0.5, deny: 0.9 }))
  end

  # @param value number
  # @param max number
  # @param segments number
  # @param warn number
  # @param deny number
  def playground(value: 8, max: 10, segments: 10, warn: 0.8, deny: 1.0)
    render(MeterComponent.new(label: "Quota", value: Integer(value), max: Integer(max), segments: Integer(segments),
      thresholds: { warn: Float(warn), deny: Float(deny) }))
  end
end
