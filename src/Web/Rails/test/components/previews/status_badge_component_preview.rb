# Lookbook previews of StatusBadgeComponent (#262).
class StatusBadgeComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Every status
  def all_statuses
    render_with_template(locals: { statuses: StatusBadgeComponent::STATUSES.keys })
  end

  # @label Custom label
  def custom_label
    render(StatusBadgeComponent.new(status: :deny, label: "BLOCKED"))
  end
end
