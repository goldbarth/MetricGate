require "test_helper"
require Rails.root.join("lib/sounds/generator").to_s

# UI sound effects, their generator and their license (#263, plan "Motion and sound", decision 8).
class SoundsTest < ActiveSupport::TestCase
  SOUNDS = Rails.root.join("app/assets/sounds")
  NAMES = %w[allow deny success].freeze
  MAX_DURATION_MS = 400

  test "one WAV file per sound effect and the license file exist, and nothing else" do
    assert_equal (NAMES.map { |name| "#{name}.wav" } + [ "LICENSE.txt" ]).sort, SOUNDS.children.map { |path| path.basename.to_s }.sort
    assert_equal NAMES, ApplicationHelper::SOUND_EFFECTS
    assert_equal NAMES, Sounds::Generator::ALL.map { |sound| sound.name.to_s }
  end

  test "the committed sound files match the generator output" do
    generated = Sounds::Generator.new.outputs

    NAMES.each do |name|
      assert generated.fetch(name.to_sym) == SOUNDS.join("#{name}.wav").binread,
        "#{name}.wav differs from the generator output; run bin/rails sounds:generate"
    end
  end

  test "every sound is a short, quiet mono 8-bit PCM WAV file" do
    NAMES.each do |name|
      bytes = SOUNDS.join("#{name}.wav").binread
      riff, size, wave, fmt, fmt_size, format, channels, rate, byte_rate, align, bits, data, data_size =
        bytes.unpack("a4Va4a4VvvVVvva4V")

      assert_equal [ "RIFF", "WAVE", "fmt ", "data" ], [ riff, wave, fmt, data ], name
      assert_equal bytes.bytesize - 8, size, name
      assert_equal [ 16, 1, 1, 8, 1 ], [ fmt_size, format, channels, bits, align ], name
      assert_equal rate, byte_rate, name
      assert_equal bytes.bytesize - 44, data_size, name

      duration_ms = data_size * 1000.0 / rate
      assert_operator duration_ms, :>, 0, name
      assert_operator duration_ms, :<=, MAX_DURATION_MS, "#{name} lasts #{duration_ms} ms"
      samples = bytes.byteslice(44..).unpack("C*")
      assert_operator samples.map { |sample| (sample - 128).abs }.max, :<=, 64, "#{name} is louder than half scale"
      assert_equal 128, samples.last, "#{name} does not end silent"
    end
  end

  test "the license file names the sounds as original works under a redistributable license" do
    license = SOUNDS.join("LICENSE.txt").read

    NAMES.each { |name| assert_includes license, "#{name}.wav" }
    assert_includes license, "lib/sounds/generator.rb"
    assert_includes license, "MIT License"
    assert_includes license, "Permission is hereby granted, free of charge"
  end

  test "Propshaft serves the sound files" do
    NAMES.each do |name|
      assert Rails.application.assets.load_path.find("#{name}.wav"), "Propshaft does not serve #{name}.wav"
    end
  end
end
