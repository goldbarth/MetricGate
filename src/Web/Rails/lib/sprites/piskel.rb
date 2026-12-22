require "json"

module Sprites
  # Piskel source file (.piskel, model version 2): one layer whose frames come from a horizontal PNG strip.
  # Piskel opens it for editing; the strip is the same image as the exported sprite sheet.
  module Piskel
    MODEL_VERSION = 2

    module_function

    def document(name:, description:, fps:, width:, height:, frames:, png:)
      layer = {
        name: "Layer 1",
        opacity: 1,
        frameCount: frames,
        chunks: [ { layout: Array.new(frames) { |index| [ index ] }, base64PNG: "data:image/png;base64,#{[ png ].pack('m0')}" } ]
      }
      JSON.pretty_generate(
        modelVersion: MODEL_VERSION,
        piskel: { name:, description:, fps:, height:, width:, layers: [ JSON.generate(layer) ], hiddenFrames: [] }
      ) + "\n"
    end

    # The PNG strip and metadata of a .piskel document, for checks against the generator output.
    def read(json)
      document = JSON.parse(json)
      piskel = document.fetch("piskel")
      layers = piskel.fetch("layers").map { |layer| JSON.parse(layer) }
      chunks = layers.flat_map { |layer| layer.fetch("chunks") }
      png = chunks.map { |chunk| chunk.fetch("base64PNG").delete_prefix("data:image/png;base64,").unpack1("m0") }
      { model_version: document.fetch("modelVersion"), piskel:, layers:, png: }
    end
  end
end
