# Lookbook previews of PixelPanelComponent (#262).
class PixelPanelComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Raised, with title
  def raised
    render(PixelPanelComponent.new(title: "Tenant").with_content("Acme Corp, customer of Reseller One."))
  end

  # @label Sunken, without title
  def sunken
    render(PixelPanelComponent.new(variant: :sunken, tag: :div).with_content("A panel without a heading."))
  end
end
