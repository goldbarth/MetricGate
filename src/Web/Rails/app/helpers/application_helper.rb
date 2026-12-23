module ApplicationHelper
  # Display preferences of this request, read from the plain preference cookie (#259).
  def ui_preferences
    @ui_preferences ||= UiPreferences.from_cookie(cookies[UiPreferences::COOKIE_NAME])
  end

  # Sound effects in app/assets/sounds (#263), played by sound_controller.js on a "sound:play" event.
  SOUND_EFFECTS = %w[allow deny success].freeze

  # Digested Propshaft URLs of the sound effects, as name => path.
  def sound_sources
    SOUND_EFFECTS.index_with { |name| audio_path("#{name}.wav") }
  end
end
