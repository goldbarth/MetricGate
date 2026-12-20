require "test_helper"

# Palette, semantic tokens, grid and WCAG AA contrast of the design tokens (#259).
class DesignTokensTest < ActiveSupport::TestCase
  THEMES = %i[dark light].freeze
  BACKGROUNDS = %w[surface surface-raised].freeze

  # WCAG AA: 4.5 for normal text, 3 for large text and UI components (borders, focus rings).
  # Text tokens must reach 4.5, so they also cover large text.
  TEXT_TOKENS = %w[text text-muted link allow deny warn].freeze
  UI_TOKENS = %w[border focus].freeze
  NORMAL_TEXT = 4.5
  UI_COMPONENT = 3.0

  REQUIRED_SEMANTIC_TOKENS = %w[surface surface-raised text text-muted link border focus allow deny warn scanline]
    .map { |token| "color-#{token}" }.freeze

  test "the palette defines between 12 and 16 base colors as hex values" do
    palette = DesignTokens.palette

    assert_includes 12..16, palette.size, "palette has #{palette.size} colors: #{palette.keys}"
    palette.each { |name, value| assert_match(/\A#\h{6}\z/, value, "--palette-#{name}") }
    assert_equal palette.size, palette.values.map(&:downcase).uniq.size, "palette repeats a color"
  end

  test "Tailwind's default colors and radii are removed" do
    assert_equal "initial", DesignTokens.theme_block.fetch("color-*")
    assert_equal "initial", DesignTokens.theme_block.fetch("radius-*")
  end

  test "spacing and pixel borders follow the 4 px grid" do
    assert_equal "4px", DesignTokens.theme_block.fetch("spacing")
    assert_equal "4px", DesignTokens.theme_block.fetch("pixel")
  end

  test "the dark theme defines the required semantic tokens" do
    missing = REQUIRED_SEMANTIC_TOKENS - DesignTokens.semantic(:dark).keys

    assert_empty missing, "dark theme lacks #{missing}"
  end

  test "the light theme defines every semantic token of the dark theme and no other" do
    assert_equal DesignTokens.semantic(:dark).keys.sort, DesignTokens.semantic(:light).keys.sort
  end

  test "every semantic color token resolves to a palette color in both themes" do
    THEMES.each do |theme|
      DesignTokens.semantic(theme).each_key do |name|
        next unless name.start_with?("color-")

        assert_match(/\A#\h{6}\z/, DesignTokens.color(theme, name.delete_prefix("color-")), "#{theme} --#{name}")
      end
    end
  end

  test "text tokens reach 4.5:1 on every background in both themes, with and without scanlines" do
    assert_pairs(TEXT_TOKENS, NORMAL_TEXT)
  end

  test "border and focus tokens reach 3:1 on every background in both themes, with and without scanlines" do
    assert_pairs(UI_TOKENS, UI_COMPONENT)
  end

  test "the scanline overlay stays subtle" do
    THEMES.each do |theme|
      assert_operator DesignTokens.scanline_opacity(theme), :>, 0, theme
      assert_operator DesignTokens.scanline_opacity(theme), :<=, 0.2, theme
    end
  end

  test "the contrast computation matches known WCAG values" do
    assert_in_delta 21.0, DesignTokens.contrast("#000000", "#ffffff"), 0.001
    assert_in_delta 1.0, DesignTokens.contrast("#777777", "#777777"), 0.001
    assert_in_delta 4.48, DesignTokens.contrast("#777777", "#ffffff"), 0.01
    assert_equal "#808080", DesignTokens.composite("#000000", "#ffffff", 0.5)
  end

  private

  # Checks each pair plain and under the scanline overlay: a stripe can cover the foreground, the
  # background or both, so all four combinations must reach the minimum.
  def assert_pairs(foregrounds, minimum)
    THEMES.each do |theme|
      scanline = DesignTokens.color(theme, "scanline")
      opacity = DesignTokens.scanline_opacity(theme)

      foregrounds.product(BACKGROUNDS).each do |foreground_token, background_token|
        foreground = DesignTokens.color(theme, foreground_token)
        background = DesignTokens.color(theme, background_token)
        variants = {
          "plain" => [ foreground, background ],
          "scanline over text" => [ DesignTokens.composite(scanline, foreground, opacity), background ],
          "scanline over background" => [ foreground, DesignTokens.composite(scanline, background, opacity) ],
          "scanline over both" => [ DesignTokens.composite(scanline, foreground, opacity), DesignTokens.composite(scanline, background, opacity) ]
        }

        variants.each do |variant, (fg, bg)|
          ratio = DesignTokens.contrast(fg, bg)
          assert_operator ratio, :>=, minimum,
            "#{theme}: --color-#{foreground_token} on --color-#{background_token} (#{variant}) is #{ratio.round(2)}:1"
        end
      end
    end
  end
end
