require "pathname"

module Sounds
  # Synthesizes the UI sound effects (#263, plan "Motion and sound") as short 8-bit square-wave chimes and
  # writes them as WAV files to app/assets/sounds. The sounds are made here from note lists, so they are
  # original and ship under the repository's MIT license (app/assets/sounds/LICENSE.txt). Stdlib only; run
  # with `bin/rails sounds:generate`.
  class Generator
    ROOT = Pathname(File.expand_path("../..", __dir__))
    OUTPUT = ROOT.join("app/assets/sounds")
    SAMPLE_RATE = 22_050
    SILENCE = 128 # unsigned 8-bit PCM center
    AMPLITUDE = 40 # well below full scale (127), so the effects stay quiet
    FADE_SAMPLES = 220 # 10 ms fade-out per note against clicks

    # frequency in Hz (nil for a rest), duration in milliseconds
    Note = Data.define(:frequency, :duration)
    Sound = Data.define(:name, :description, :notes) do
      def duration = notes.sum(&:duration)
    end

    ALL = [
      Sound.new(:allow, "Check allowed: two rising notes",
        [ Note.new(659.25, 60), Note.new(987.77, 90) ]),
      Sound.new(:deny, "Check denied: two falling low notes",
        [ Note.new(220.0, 90), Note.new(164.81, 140) ]),
      Sound.new(:success, "Success: rising C major arpeggio",
        [ Note.new(523.25, 60), Note.new(659.25, 60), Note.new(783.99, 60), Note.new(1046.5, 140) ])
    ].freeze

    def initialize(sounds: ALL)
      @sounds = sounds
    end

    # name => WAV bytes
    def outputs
      @sounds.to_h { |sound| [ sound.name, wav(samples(sound)) ] }
    end

    def write(output = OUTPUT)
      output.mkpath
      outputs.map do |name, bytes|
        path = output.join("#{name}.wav")
        path.binwrite(bytes)
        path
      end
    end

    private

    def samples(sound)
      sound.notes.flat_map do |note|
        count = SAMPLE_RATE * note.duration / 1000
        next Array.new(count, SILENCE) unless note.frequency

        period = SAMPLE_RATE / note.frequency
        Array.new(count) do |index|
          level = (index % period) < period / 2 ? AMPLITUDE : -AMPLITUDE
          fade = [ 1.0, (count - index).to_f / FADE_SAMPLES ].min
          SILENCE + (level * fade).round
        end
      end
    end

    # Mono 8-bit PCM RIFF/WAVE.
    def wav(samples)
      data = samples.pack("C*")
      [
        "RIFF", 36 + data.bytesize, "WAVE",
        "fmt ", 16, 1, 1, SAMPLE_RATE, SAMPLE_RATE, 1, 8,
        "data", data.bytesize
      ].pack("a4Va4a4VvvVVvva4V") + data
    end
  end
end
