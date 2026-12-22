# Lookbook previews of PixelInputComponent (#262).
class PixelInputComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Default
  def default
    render(PixelInputComponent.new(field: :name, label: "Tenant name"))
  end

  # @label With hint
  def with_hint
    render(PixelInputComponent.new(field: :name, label: "Tenant name", hint: "Shown in the hierarchy map."))
  end

  # @label Field errors from a ValidationError
  def with_errors
    render(PixelInputComponent.new(field: :name, label: "Tenant name", value: "", hint: "Shown in the hierarchy map.",
      errors: { name: [ "is required", "must be at most 100 characters" ] }))
  end
end
