# Content box with the stepped pixel border (#262; plan "Design tokens"). With a title, the panel is a
# region labelled by its heading.
class PixelPanelComponent < ViewComponent::Base
  VARIANTS = %i[raised sunken].freeze
  TAGS = %i[section div article aside].freeze

  def initialize(title: nil, heading_level: 2, variant: :raised, tag: :section, id: nil)
    @title = title
    @heading_level = heading_level
    @variant = variant.to_sym
    @tag = tag.to_sym
    @id = id

    raise ArgumentError, "unknown panel variant #{variant.inspect}" unless VARIANTS.include?(@variant)
    raise ArgumentError, "unknown panel tag #{tag.inspect}" unless TAGS.include?(@tag)
    raise ArgumentError, "heading_level must be 1 to 6" unless (1..6).cover?(heading_level)
  end

  def call
    content_tag(@tag, id: @id, class: [ "pixel-panel", "pixel-panel-#{@variant}" ],
      aria: { labelledby: (heading_id if @title) }) do
      safe_join([ heading, content ].compact)
    end
  end

  private

  def heading
    content_tag("h#{@heading_level}", @title, id: heading_id, class: "pixel-panel-title") if @title
  end

  def heading_id
    @heading_id ||= "#{@id || "pixel-panel-#{SecureRandom.hex(4)}"}-title"
  end
end
