# Lookbook previews of StateViewComponent (#262): one preview per UI state, and all of them on one page.
class StateViewComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label All states
  def all_states
    render_with_template(locals: { states: StateViewComponent::STATES.keys })
  end

  def loading = render(StateViewComponent.new(state: :loading))
  def empty = render(StateViewComponent.new(state: :empty))
  def success = render(StateViewComponent.new(state: :success))

  # @label Validation error with field errors
  def validation_error
    render_with_template
  end

  # @label 401
  def unauthenticated = render(StateViewComponent.new(state: :unauthenticated))
  # @label 403
  def forbidden = render(StateViewComponent.new(state: :forbidden))
  # @label 404
  def not_found = render(StateViewComponent.new(state: :not_found))

  # @label 409 with ProblemDetails detail
  def conflict
    render(StateViewComponent.new(state: :conflict, message: "Tenant still has child tenants."))
  end

  # @label Backend unreachable, with retry
  def unavailable = render(StateViewComponent.new(state: :unavailable, retry_url: "#retry"))

  # @label Unexpected response (500)
  def unexpected = render(StateViewComponent.new(state: :unexpected))
end
