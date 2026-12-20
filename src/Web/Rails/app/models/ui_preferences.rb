# Display preferences from the preference cookie (#259, plan decision 9): theme, scanlines and sound.
#
# A plain cookie, separate from the session cookie, written by the header toggles
# (preferences_controller.js) with SameSite=Lax and Secure. It holds only these three values, e.g.
# "theme=light&scanlines=off&sound=off". The server reads it to render the theme class on the first
# response, so the page never flashes the wrong theme. Missing or unknown values fall back to the
# defaults: dark theme, scanlines on, sound off.
class UiPreferences < Data.define(:theme, :scanlines, :sound)
  COOKIE_NAME = "metricgate_prefs"

  ALLOWED = {
    theme: %w[dark light],
    scanlines: %w[on off],
    sound: %w[off on]
  }.freeze

  DEFAULTS = ALLOWED.transform_values(&:first).freeze

  def self.from_cookie(value)
    pairs = value.to_s.split("&").filter_map { |pair| pair.split("=", 2) if pair.include?("=") }.to_h
    new(**ALLOWED.to_h { |key, allowed| [ key, allowed.include?(pairs[key.to_s]) ? pairs[key.to_s] : DEFAULTS[key] ] })
  end

  def light?
    theme == "light"
  end

  def scanlines?
    scanlines == "on"
  end

  def sound?
    sound == "on"
  end

  # Classes for the <html> element; theme.css and application.css switch on them.
  def html_class
    [ "theme-#{theme}", ("scanlines" if scanlines?) ].compact.join(" ")
  end
end
