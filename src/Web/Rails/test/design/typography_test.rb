require "test_helper"

# Typography tokens, self-hosted fonts and their licenses (#260, plan "UI concept" > "Typography").
class TypographyTest < ActiveSupport::TestCase
  STYLESHEET = Rails.root.join("app/assets/tailwind/application.css")
  FONTS = Rails.root.join("app/assets/fonts")
  DISPLAY_SELECTORS = %w[h1 h2 h3 h4 h5 h6 label button].freeze
  DISPLAY_INPUT_TYPES = %w[button submit reset].freeze
  FONT_FAMILIES = { "Pixelify Sans" => "pixelify-sans", "IBM Plex Mono" => "ibm-plex-mono" }.freeze

  test "typography is exposed as theme tokens and Tailwind's default families are removed" do
    tokens = DesignTokens.theme_block

    assert_equal "initial", tokens.fetch("font-*")
    assert_match(/\A"Pixelify Sans",/, tokens.fetch("font-display"))
    assert_match(/\A"IBM Plex Mono",.*\bmonospace\z/, tokens.fetch("font-body"))
    assert_equal "var(--font-body)", tokens.fetch("default-font-family")
    assert_equal "var(--font-body)", tokens.fetch("default-mono-font-family")
    assert_equal [ "font-body", "font-display" ], tokens.keys.grep(/\Afont-(?!\*)/).sort
  end

  test "the minimum size token for the pixel font is 16 px" do
    assert_equal "16px", DesignTokens.theme_block.fetch("display-min-size")
  end

  test "only headline, label and button styles assign the pixel font, never below the minimum size" do
    rules = display_font_rules

    assert_equal 1, rules.size, "rules assigning --font-display: #{rules.map(&:first)}"
    selectors, declarations = rules.first
    assert_equal DISPLAY_SELECTORS.sort, selectors.reject { |s| s.start_with?("input") }.sort
    assert_equal [ %(input:where(#{DISPLAY_INPUT_TYPES.map { |type| %([type="#{type}"]) }.join(", ")})) ],
      selectors.select { |s| s.start_with?("input") }
    assert_equal "max(var(--display-min-size), 1em)", declarations.fetch("font-size")
  end

  test "the pixel font is named only in its token and its font face" do
    named = stylesheets.sum { |path| strip_comments(path.read).scan(/Pixelify Sans/).size }

    assert_equal 2, named, "Pixelify Sans appears outside --font-display and its @font-face"
  end

  test "body text uses the mono font with tabular figures" do
    body = rules_of(STYLESHEET).find { |selectors, _| selectors == [ "body" ] }&.last

    assert body, "no body rule in #{STYLESHEET.basename}"
    assert_equal "var(--font-body)", body.fetch("font-family")
    assert_equal "tabular-nums", body.fetch("font-variant-numeric")
  end

  test "every font face is a self-hosted WOFF2 file next to an OFL license" do
    faces = font_faces

    assert_equal FONT_FAMILIES.keys.sort, faces.map(&:first).uniq.sort
    faces.each do |family, url|
      assert_match %r{\A/#{FONT_FAMILIES.fetch(family)}/[\w-]+\.woff2\z}, url, family
      file = FONTS.join(url.delete_prefix("/"))
      assert file.file?, "#{family}: #{file.relative_path_from(Rails.root)} is missing"
      assert_equal "wOF2", file.binread(4), "#{file.basename} is not a WOFF2 file"
    end
  end

  test "an OFL license file is present next to each font" do
    FONT_FAMILIES.each_value do |directory|
      license = FONTS.join(directory, "OFL.txt")

      assert license.file?, "#{license.relative_path_from(Rails.root)} is missing"
      assert_match(/SIL OPEN FONT LICENSE Version 1\.1/i, license.read)
    end
  end

  test "stylesheets load nothing from another host" do
    external = stylesheets.flat_map do |path|
      strip_comments(path.read).scan(%r{(?:url\(\s*["']?|@import\s+["'])((?:https?:)?//[^"')\s]+)}i).flatten
    end

    assert_empty external
  end

  private

  def stylesheets
    Dir.glob(Rails.root.join("app/assets/{tailwind,stylesheets}/**/*.css")).map { |path| Pathname(path) }
  end

  def strip_comments(css)
    css.gsub(%r{/\*.*?\*/}m, "")
  end

  # [selectors, declarations] of every innermost rule; at-rule blocks such as @layer are descended into.
  def rules_of(path)
    strip_comments(path.read).scan(/([^{};]+)\{([^{}]*)\}/).map do |selector_text, body|
      selectors = selector_text.strip.split(/,(?![^(]*\))/).map { |selector| selector.squish }
      declarations = body.split(";").filter_map do |declaration|
        name, value = declaration.split(":", 2).map(&:strip)
        [ name, value.squish ] if value
      end
      [ selectors, declarations.to_h ]
    end
  end

  def display_font_rules
    stylesheets.flat_map { |path| rules_of(path) }
      .select { |_, declarations| declarations.values.any? { |value| value.include?("--font-display") } }
  end

  def font_faces
    rules_of(STYLESHEET).select { |selectors, _| selectors == [ "@font-face" ] }.map do |_, declarations|
      [ declarations.fetch("font-family").delete('"'), declarations.fetch("src")[/url\("([^"]+)"\)/, 1] ]
    end
  end
end
