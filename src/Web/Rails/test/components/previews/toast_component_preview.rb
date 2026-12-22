# Lookbook previews of ToastComponent (#262).
class ToastComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Every status
  def all_statuses
    render(ToastComponent.new(messages: [
      { text: "Tenant created.", status: :allow },
      { text: "Check denied: quota exhausted.", status: :deny },
      { text: "Plan exceeds the parent's ceiling.", status: :warn },
      { text: "Hierarchy refreshed.", status: :info }
    ]))
  end

  # @label Empty region (target for Turbo Streams)
  def empty_region
    render(ToastComponent.new)
  end
end
