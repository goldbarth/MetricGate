# Button in the pixel style (#262). With href it renders a link that looks like a button, for actions
# that are navigations (for example the retry of the unreachable state); otherwise a real <button>.
# Both take the keyboard focus and show the pixel focus outline (:focus-visible in application.css).
#
# Further HTML attributes (data, aria, form, name, value) are passed through.
class PixelButtonComponent < ViewComponent::Base
  VARIANTS = %i[primary secondary danger].freeze
  TYPES = %i[button submit reset].freeze

  def initialize(variant: :primary, type: :button, href: nil, disabled: false, **html_attributes)
    @variant = variant.to_sym
    @type = type.to_sym
    @href = href
    @disabled = disabled
    @html_attributes = html_attributes

    raise ArgumentError, "unknown button variant #{variant.inspect}" unless VARIANTS.include?(@variant)
    raise ArgumentError, "unknown button type #{type.inspect}" unless TYPES.include?(@type)
    raise ArgumentError, "a link button cannot be disabled" if href && disabled
    raise ArgumentError, "pass the variant instead of a class" if html_attributes.key?(:class)
  end

  def call
    if @href
      tag.a(content, href: @href, class: classes, **@html_attributes)
    else
      tag.button(content, type: @type, disabled: @disabled, class: classes, **@html_attributes)
    end
  end

  private

  def classes
    [ "pixel-button", "pixel-button-#{@variant}" ]
  end
end
