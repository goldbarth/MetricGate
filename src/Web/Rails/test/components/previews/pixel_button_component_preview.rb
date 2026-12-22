# Lookbook previews of PixelButtonComponent (#262).
class PixelButtonComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Every variant
  def variants
    render_with_template(locals: { variants: PixelButtonComponent::VARIANTS })
  end

  # @label Disabled
  def disabled
    render(PixelButtonComponent.new(disabled: true).with_content("Unavailable"))
  end

  # @label Link that looks like a button
  def link
    render(PixelButtonComponent.new(href: "#retry").with_content("Try again"))
  end
end
