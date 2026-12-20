# Reads the design tokens from app/assets/tailwind/theme.css (#259) and computes WCAG contrast ratios.
module DesignTokens
  TOKEN_FILE = Rails.root.join("app/assets/tailwind/theme.css")
  DECLARATION = /--([\w*-]+)\s*:\s*([^;]+);/

  module_function

  def source
    TOKEN_FILE.read.gsub(%r{/\*.*?\*/}m, "")
  end

  # Declarations of the @theme block: palette, dark semantic tokens, spacing.
  def theme_block
    declarations(source[/@theme static \{(.*?)^\}/m, 1] || raise("no @theme static block in #{TOKEN_FILE}"))
  end

  def light_block
    declarations(source[/html\.theme-light \{(.*?)\}/m, 1] || raise("no html.theme-light block in #{TOKEN_FILE}"))
  end

  def palette
    theme_block.select { |name, _| name.start_with?("palette-") }.transform_keys { |name| name.delete_prefix("palette-") }
  end

  # Semantic --color-* tokens and the scanline opacity of one theme, with palette references kept as written.
  def semantic(theme)
    block = theme == :dark ? theme_block : light_block
    block.select { |name, value| (name.start_with?("color-") && value != "initial") || name == "scanline-opacity" }
  end

  # Hex value of a semantic color token, resolved through the palette.
  def color(theme, token)
    reference = semantic(theme).fetch("color-#{token}") { raise "#{theme} theme does not define --color-#{token}" }
    name = reference[/\Avar\(--palette-([\w-]+)\)\z/, 1] or raise "--color-#{token} is not a palette reference: #{reference}"
    palette.fetch(name) { raise "--color-#{token} refers to unknown palette color #{name}" }
  end

  def scanline_opacity(theme)
    Float(semantic(theme).fetch("scanline-opacity"))
  end

  def declarations(block)
    block.scan(DECLARATION).to_h { |name, value| [ name, value.strip ] }
  end

  def rgb(hex)
    hex.delete_prefix("#").scan(/../).map { |channel| channel.to_i(16) }
  end

  # The color seen where `overlay` lies over `base` with the given opacity (sRGB compositing, as browsers do).
  def composite(overlay, base, opacity)
    "#" + rgb(overlay).zip(rgb(base)).map { |top, bottom| format("%02x", (top * opacity + bottom * (1 - opacity)).round) }.join
  end

  # WCAG 2.2 relative luminance.
  def luminance(hex)
    red, green, blue = rgb(hex).map do |channel|
      value = channel / 255.0
      value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055)**2.4
    end
    0.2126 * red + 0.7152 * green + 0.0722 * blue
  end

  def contrast(first, second)
    lighter, darker = [ luminance(first), luminance(second) ].sort.reverse
    (lighter + 0.05) / (darker + 0.05)
  end
end
