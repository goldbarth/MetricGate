# Pixel sprite of a UI state (#261, #262; plan "Accessibility": sprites with alt text, or aria-hidden
# when purely decorative).
#
# The sheets and their animations live in app/assets/tailwind/sprites.css. A sprite is a CSS background,
# so a meaningful one is a span with role="img" and the alt text as its accessible name. A sprite
# without alt text must be declared decorative and is hidden from assistive technology.
class SpriteComponent < ViewComponent::Base
  STATES = %i[
    loading empty success validation_error unauthenticated forbidden not_found conflict unavailable
  ].freeze
  SCALES = (1..4)

  def initialize(state:, alt: nil, decorative: false, scale: 2)
    @state = state.to_sym
    @alt = alt
    @decorative = decorative
    @scale = scale

    raise ArgumentError, "unknown sprite state #{state.inspect}" unless STATES.include?(@state)
    raise ArgumentError, "sprite scale must be an integer from 1 to 4" unless scale.is_a?(Integer) && SCALES.cover?(scale)
    raise ArgumentError, "a sprite needs alt text or decorative: true" if !decorative && alt.blank?
    raise ArgumentError, "a decorative sprite takes no alt text" if decorative && alt.present?
  end

  def call
    tag.span(class: [ "sprite", "sprite-#{@state.to_s.dasherize}", "sprite-scale-#{@scale}" ],
      data: { sprite: @state }, **accessibility_attributes)
  end

  private

  def accessibility_attributes
    @decorative ? { aria: { hidden: "true" } } : { role: "img", aria: { label: @alt } }
  end
end
