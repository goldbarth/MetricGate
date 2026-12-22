# Lookbook previews of SpriteComponent (#262).
class SpriteComponentPreview < ViewComponent::Preview
  layout "component_preview"

  # @label Every state, with alt text
  def all_states
    render_with_template(locals: { states: SpriteComponent::STATES })
  end

  # @label Scale factors
  def scales
    render_with_template
  end

  # @label Decorative (aria-hidden)
  def decorative
    render(SpriteComponent.new(state: :empty, decorative: true))
  end

  # @param state select { choices: [loading, empty, success, validation_error, unauthenticated, forbidden, not_found, conflict, unavailable] }
  # @param scale select { choices: [1, 2, 3, 4] }
  def playground(state: "loading", scale: 2)
    render(SpriteComponent.new(state: state, alt: state.to_s.humanize, scale: Integer(scale)))
  end
end
