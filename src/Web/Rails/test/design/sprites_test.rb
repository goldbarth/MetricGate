require "test_helper"
require Rails.root.join("lib/sprites/generator").to_s

# UI state sprites, their generator and their CSS (#261, plan "UI concept" > "UI states as sprites",
# "Assets", "Motion and sound").
class SpritesTest < ActiveSupport::TestCase
  SPRITES = Rails.root.join("app/assets/images/sprites")
  STYLESHEET = Rails.root.join("app/assets/tailwind/sprites.css")
  # One sprite per UI state of the plan's table (states from #187).
  STATES = {
    "loading" => "Loading", "empty" => "Empty", "success" => "Success", "validation_error" => "Validation error",
    "unauthenticated" => "401", "forbidden" => "403", "not_found" => "404", "conflict" => "409",
    "unavailable" => "Backend unreachable"
  }.freeze
  FRAME_SIZES = [ 16, 32 ].freeze
  SCALE_FACTORS = (1..4).freeze
  TRANSITION_LIMIT_MS = 400
  SCALED = "var(--sprite-scale)"

  test "one sprite sheet and one Piskel source file exist per UI state, and nothing else" do
    expected = STATES.keys.flat_map { |name| [ "#{name}.png", "#{name}.piskel" ] }

    assert_equal expected.sort, SPRITES.children.map { |path| path.basename.to_s }.sort
    assert_equal STATES.keys, Sprites::Catalog::ALL.map(&:name)
  end

  test "every frame is 16x16 or 32x32 according to the PNG header" do
    STATES.each_key do |name|
      width, height = Sprites::Png.dimensions(SPRITES.join("#{name}.png").binread)

      assert_includes FRAME_SIZES, height, "#{name}.png frame height"
      assert_equal 0, width % height, "#{name}.png is not a strip of square frames (#{width}x#{height})"
    end
  end

  test "the committed sprite sheets match the generator output" do
    generated.each do |output|
      image = Sprites::Png.decode(SPRITES.join("#{output.sprite.name}.png").binread)

      assert_equal output.sprite.size * output.sprite.frame_count, image.width, output.sprite.name
      assert_equal output.sprite.size, image.height, output.sprite.name
      assert image.pixels == output.pixels, "#{output.sprite.name}.png is out of date: run bin/rails sprites:generate"
    end
  end

  test "the committed Piskel sources match the generator output and hold the same frames" do
    generated.each do |output|
      committed = Sprites::Piskel.read(SPRITES.join("#{output.sprite.name}.piskel").read)
      expected = Sprites::Piskel.read(output.piskel)
      message = "#{output.sprite.name}.piskel is out of date: run bin/rails sprites:generate"

      assert_equal expected[:piskel].except("layers"), committed[:piskel].except("layers"), message
      assert_equal expected[:layers].map { |layer| layer.except("chunks") }, committed[:layers].map { |layer| layer.except("chunks") }, message
      assert_equal [ output.sprite.frame_count.times.map { |index| [ index ] } ], committed[:layers].flat_map { |layer| layer["chunks"].map { |chunk| chunk["layout"] } }, message
      assert committed[:png].map { |png| Sprites::Png.decode(png).pixels } == [ output.pixels ], message
      assert_equal Sprites::Piskel::MODEL_VERSION, committed[:model_version], message
    end
  end

  test "every opaque pixel uses a palette color of the design tokens and no pixel is translucent" do
    palette = DesignTokens.palette.values.map { |hex| DesignTokens.rgb(hex) }

    STATES.each_key do |name|
      pixels = Sprites::Png.decode(SPRITES.join("#{name}.png").binread).pixels.flatten(1)

      assert_empty pixels.map(&:last).uniq - [ 0, 255 ], "#{name}.png has translucent pixels"
      foreign = pixels.select { |pixel| pixel.last == 255 }.map { |pixel| pixel.first(3) }.uniq - palette
      assert_empty foreign, "#{name}.png uses colors outside the palette"
    end
  end

  test "the generator reads the palette from the design tokens" do
    assert_equal DesignTokens.palette.transform_values { |hex| DesignTokens.rgb(hex) }, Sprites::Generator.palette
    assert_empty Sprites::Catalog::LEGEND.values.compact - DesignTokens.palette.keys
  end

  test "the generator rejects frame sizes other than 16x16 and 32x32" do
    sprite = Sprites::Catalog::Sprite.new(name: "x", state: :x, description: "", fps: 1, frames: [ Array.new(8) { "." * 8 } ])

    error = assert_raises(ArgumentError) { Sprites::Generator.new(sprites: [ sprite ]).outputs }
    assert_match(/16x16 or 32x32/, error.message)
  end

  test "the generator rejects pixels that are not palette colors" do
    frame = Array.new(16) { "." * 16 }
    frame[3] = "Z" + "." * 15
    sprite = Sprites::Catalog::Sprite.new(name: "x", state: :x, description: "", fps: 1, frames: [ frame ])
    error = assert_raises(ArgumentError) { Sprites::Generator.new(sprites: [ sprite ]).outputs }
    assert_match(/unknown pixels \["Z"\]/, error.message)

    known = Sprites::Catalog::Sprite.new(name: "x", state: :x, description: "", fps: 1, frames: [ Array.new(16) { "K" * 16 } ])
    error = assert_raises(ArgumentError) { Sprites::Generator.new(sprites: [ known ], palette: {}).outputs }
    assert_match(/not a palette color/, error.message)
  end

  test "the PNG decoder reverses every filter type" do
    pixels = [ [ [ 10, 20, 30, 255 ], [ 40, 50, 60, 0 ] ], [ [ 70, 80, 90, 255 ], [ 100, 110, 120, 255 ] ], [ [ 1, 2, 3, 4 ], [ 5, 6, 7, 8 ] ] ]
    raw = pixels.map { |row| row.flatten }
    filtered = [
      [ 1 ] + raw[0].each_with_index.map { |byte, i| (byte - (i >= 4 ? raw[0][i - 4] : 0)) & 0xff },
      [ 2 ] + raw[1].each_with_index.map { |byte, i| (byte - raw[0][i]) & 0xff },
      [ 4 ] + raw[2].each_with_index.map { |byte, i| (byte - Sprites::Png.paeth(i >= 4 ? raw[2][i - 4] : 0, raw[1][i], i >= 4 ? raw[1][i - 4] : 0)) & 0xff }
    ]
    header = [ 2, 3, 8, 6, 0, 0, 0 ].pack("NNCCCCC")
    png = Sprites::Png::SIGNATURE + Sprites::Png.chunk("IHDR", header) +
      Sprites::Png.chunk("IDAT", Zlib::Deflate.deflate(filtered.flatten.pack("C*"))) + Sprites::Png.chunk("IEND", "")

    assert_equal pixels, Sprites::Png.decode(png).pixels
    assert_equal pixels, Sprites::Png.decode(Sprites::Png.encode(pixels)).pixels
    assert_equal [ 2, 3 ], Sprites::Png.dimensions(png)
  end

  test "sprites render pixelated and are sized only by integer multiples of their base size" do
    base = declarations_of(".sprite").first

    assert_equal "pixelated", base.fetch("image-rendering")
    assert_equal "calc(var(--sprite-size) * #{SCALED})", base.fetch("width")
    assert_equal "calc(var(--sprite-size) * #{SCALED})", base.fetch("height")
    assert_equal "calc(var(--sprite-size) * var(--sprite-frames) * #{SCALED}) calc(var(--sprite-size) * #{SCALED})", base.fetch("background-size")
    assert_equal "calc(var(--sprite-size) * var(--sprite-rest-frame) * #{SCALED} * -1) 0", base.fetch("background-position")
    assert_equal "no-repeat", base.fetch("background-repeat")
  end

  test "every scale factor is a positive integer" do
    scales = rules.flat_map { |selectors, declarations| declarations.key?("--sprite-scale") ? [ [ selectors, declarations["--sprite-scale"] ] ] : [] }

    assert_equal [ ".sprite", *SCALE_FACTORS.map { |factor| ".sprite-scale-#{factor}" } ], scales.map { |selectors, _| selectors.join(", ") }
    scales.each { |selectors, value| assert_match(/\A[1-9]\d*\z/, value, selectors.join(", ")) }
    SCALE_FACTORS.each { |factor| assert_equal factor.to_s, declarations_of(".sprite-scale-#{factor}").first.fetch("--sprite-scale") }
  end

  test "sprite styles never scale by other means than the integer scale factor" do
    css = strip_comments(STYLESHEET.read)

    refute_match(/(?<![\w-])(?:zoom|transform|scale)\s*:/, css)
    refute_match(/image-rendering\s*:(?!\s*pixelated\s*;)/, css)
  end

  test "each sprite class matches its sheet: base size, frame count, image and steps" do
    STATES.each_key do |name|
      width, height = Sprites::Png.dimensions(SPRITES.join("#{name}.png").binread)
      frames = width / height
      declarations = declarations_of(".sprite-#{name.dasherize}").first

      assert declarations, "no .sprite-#{name.dasherize} rule"
      assert_equal "#{height}px", declarations.fetch("--sprite-size"), name
      assert_equal frames.to_s, declarations.fetch("--sprite-frames"), name
      assert_equal %(url("/sprites/#{name}.png")), declarations.fetch("background-image"), name
      rest = Integer(declarations.fetch("--sprite-rest-frame", "0"))
      assert_includes 0...frames, rest, "#{name} rest frame"

      if frames > 1
        animation = parse_animation(declarations.fetch("animation") { flunk "#{name} has #{frames} frames but no animation" })
        assert_equal "sprite-frames", animation[:name], name
        assert_equal frames, animation[:steps], "#{name} must step through its #{frames} frames"
      else
        refute declarations.key?("animation"), "#{name} has a single frame"
      end
    end
  end

  test "one-shot sprite animations finish within 400 ms; only loops repeat" do
    animations = rules.flat_map { |selectors, declarations| declarations.key?("animation") ? [ [ selectors.join(", "), declarations["animation"] ] ] : [] }
      .reject { |_, value| value == "none" }

    assert_equal %w[.sprite-loading .sprite-empty .sprite-success .sprite-validation-error .sprite-unavailable], animations.map(&:first)
    animations.each do |selector, value|
      animation = parse_animation(value)
      next if animation[:iterations] == :infinite

      total = animation[:duration_ms] * animation[:iterations]
      assert_operator total, :<, TRANSITION_LIMIT_MS, "#{selector}: #{value}"
    end
    assert_equal [ "loading", "empty", "unavailable" ],
      animations.select { |_, value| parse_animation(value)[:iterations] == :infinite }.map { |selector, _| selector.delete_prefix(".sprite-") }
  end

  test "every transition in the stylesheets is shorter than 400 ms" do
    stylesheets = Dir.glob(Rails.root.join("app/assets/{tailwind,stylesheets}/**/*.css"))
    durations = stylesheets.flat_map { |path| transition_durations(strip_comments(File.read(path))) }

    assert_includes stylesheets, STYLESHEET.to_s
    durations.each { |milliseconds| assert_operator milliseconds, :<, TRANSITION_LIMIT_MS }
    assert_equal [ 150.0, 2000.0, 300.0 ], transition_durations("a { transition: color 150ms steps(2), opacity 2s 0s; } b{transition-duration:.3s}")
  end

  test "reduced motion turns sprite animations off and keeps the rest frame visible" do
    css = strip_comments(STYLESHEET.read)
    reduced = css[/@media \(prefers-reduced-motion: reduce\) \{\s*\.sprite \{([^}]*)\}/, 1]

    assert reduced, "no prefers-reduced-motion rule for .sprite"
    assert_match(/animation:\s*none;/, reduced)
    assert_equal "3", declarations_of(".sprite-success").first.fetch("--sprite-rest-frame"), "success rests on the open gate"
  end

  test "the stylesheet is part of the Tailwind build and the sheets are served by Propshaft" do
    assert_match(/^@import "\.\/sprites\.css";$/, Rails.root.join("app/assets/tailwind/application.css").read)
    STATES.each_key do |name|
      assert Rails.application.assets.load_path.find("sprites/#{name}.png"), "Propshaft does not serve sprites/#{name}.png"
    end
  end

  private

  def generated
    @generated ||= Sprites::Generator.new.outputs
  end

  def strip_comments(css)
    css.gsub(%r{/\*.*?\*/}m, "")
  end

  # [selectors, declarations] of every innermost rule of sprites.css; at-rule blocks are descended into.
  def rules
    @rules ||= strip_comments(STYLESHEET.read).scan(/([^{};]+)\{([^{}]*)\}/).map do |selector_text, body|
      declarations = body.split(";").filter_map do |declaration|
        name, value = declaration.split(":", 2).map(&:strip)
        [ name, value.squish ] if value
      end
      [ selector_text.split(",").map(&:squish), declarations.to_h ]
    end
  end

  def declarations_of(selector)
    rules.select { |selectors, _| selectors == [ selector ] }.map(&:last)
  end

  def parse_animation(value)
    tokens = value.split
    duration = tokens.find { |token| token.match?(/\A\d*\.?\d+m?s\z/) } or flunk "no duration in #{value}"
    number, unit = duration.match(/\A(\d*\.?\d+)(ms|s)\z/).captures
    iterations = tokens.include?("infinite") ? :infinite : Integer(tokens.find { |token| token.match?(/\A\d+\z/) } || "1")
    {
      name: tokens.first,
      duration_ms: milliseconds(number, unit),
      steps: value[/steps\((\d+)/, 1]&.to_i,
      iterations:
    }
  end

  # Durations of transition and transition-duration declarations; a delay of 0s counts as a duration of 0.
  def transition_durations(css)
    css.scan(/(?:^|[;{\s])transition(?:-duration)?\s*:\s*([^;}]+)/).flatten
      .flat_map { |value| value.scan(/(?<![\w.-])(\d*\.?\d+)(ms|s)\b/) }
      .map { |number, unit| milliseconds(number, unit) }
      .reject(&:zero?)
  end

  def milliseconds(number, unit)
    unit == "s" ? Float(number) * 1000 : Float(number)
  end
end
