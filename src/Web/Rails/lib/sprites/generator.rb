require "pathname"
require_relative "png"
require_relative "piskel"
require_relative "catalog"

module Sprites
  # Renders the pixel grids of Sprites::Catalog into sprite sheets (PNG, frames side by side) and Piskel
  # source files under app/assets/images/sprites. Stdlib only; run with `bin/rails sprites:generate`.
  class Generator
    ROOT = Pathname(File.expand_path("../..", __dir__))
    TOKEN_FILE = ROOT.join("app/assets/tailwind/theme.css")
    OUTPUT = ROOT.join("app/assets/images/sprites")
    FRAME_SIZES = [ 16, 32 ].freeze
    OPAQUE = 255

    Output = Data.define(:sprite, :pixels, :png, :piskel)

    def initialize(sprites: Catalog::ALL, palette: self.class.palette)
      @sprites = sprites
      @palette = palette
    end

    # Palette colors of the #259 design tokens as name => [r, g, b].
    def self.palette(token_file = TOKEN_FILE)
      theme = token_file.read.gsub(%r{/\*.*?\*/}m, "")[/@theme static \{(.*?)^\}/m, 1] or raise "no @theme static block in #{token_file}"
      theme.scan(/--palette-([\w-]+)\s*:\s*#(\h{6})\s*;/).to_h { |name, hex| [ name, hex.scan(/../).map { |channel| channel.to_i(16) } ] }
    end

    def outputs
      @sprites.map do |sprite|
        validate(sprite)
        pixels = sheet(sprite)
        png = Png.encode(pixels)
        piskel = Piskel.document(
          name: sprite.name, description: sprite.description, fps: sprite.fps,
          width: sprite.size, height: sprite.size, frames: sprite.frame_count, png:
        )
        Output.new(sprite:, pixels:, png:, piskel:)
      end
    end

    # Writes every sheet and source file and returns the written paths.
    def write(directory = OUTPUT)
      directory.mkpath
      outputs.flat_map do |output|
        png_path = directory.join("#{output.sprite.name}.png")
        piskel_path = directory.join("#{output.sprite.name}.piskel")
        png_path.binwrite(output.png)
        piskel_path.write(output.piskel)
        [ png_path, piskel_path ]
      end
    end

    private

    def validate(sprite)
      size = sprite.size
      raise ArgumentError, "#{sprite.name}: frames must be 16x16 or 32x32, not #{size} rows" unless FRAME_SIZES.include?(size)

      sprite.frames.each_with_index do |frame, index|
        raise ArgumentError, "#{sprite.name} frame #{index}: #{frame.size} rows, expected #{size}" unless frame.size == size

        frame.each_with_index do |row, y|
          raise ArgumentError, "#{sprite.name} frame #{index} row #{y}: #{row.size} pixels, expected #{size}" unless row.size == size

          unknown = row.chars.uniq - Catalog::LEGEND.keys
          raise ArgumentError, "#{sprite.name} frame #{index} row #{y}: unknown pixels #{unknown}" if unknown.any?
        end
      end
    end

    # One row of the sheet holds row y of every frame, left to right.
    def sheet(sprite)
      Array.new(sprite.size) do |y|
        sprite.frames.flat_map { |frame| frame.fetch(y).chars.map { |char| rgba(char, sprite) } }
      end
    end

    def rgba(char, sprite)
      name = Catalog::LEGEND.fetch(char)
      return [ 0, 0, 0, 0 ] unless name

      @palette.fetch(name) { raise ArgumentError, "#{sprite.name}: #{name} is not a palette color in #{TOKEN_FILE.basename}" } + [ OPAQUE ]
    end
  end
end
