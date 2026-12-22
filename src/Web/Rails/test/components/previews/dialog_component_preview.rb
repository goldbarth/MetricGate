# Lookbook previews of DialogComponent (#262). Open the dialog with the trigger button.
class DialogComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Text
  def default
    render(DialogComponent.new(title: "About quotas", trigger_label: "Show details")
      .with_content("A quota is the number of requests a tenant may make per period."))
  end

  # @label With a form field
  def with_form
    render_with_template
  end
end
