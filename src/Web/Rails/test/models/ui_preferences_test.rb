require "test_helper"

# Display preferences from the plain preference cookie (#259, plan decision 9).
class UiPreferencesTest < ActiveSupport::TestCase
  test "without a cookie the defaults apply: dark theme, scanlines on, sound off" do
    preferences = UiPreferences.from_cookie(nil)

    assert_equal "dark", preferences.theme
    assert preferences.scanlines?
    refute preferences.sound?
    refute preferences.light?
    assert_equal "theme-dark scanlines", preferences.html_class
  end

  test "reads all three preferences from the cookie" do
    preferences = UiPreferences.from_cookie("theme=light&scanlines=off&sound=on")

    assert_equal "light", preferences.theme
    assert preferences.light?
    refute preferences.scanlines?
    assert preferences.sound?
    assert_equal "theme-light", preferences.html_class
  end

  test "keeps the defaults for preferences the cookie leaves out" do
    preferences = UiPreferences.from_cookie("theme=light")

    assert_equal UiPreferences.new(theme: "light", scanlines: "on", sound: "off"), preferences
  end

  test "unknown or malformed values fall back to the defaults" do
    defaults = UiPreferences.from_cookie(nil)

    [
      "", "garbage", "theme", "theme=", "theme=blue&scanlines=maybe&sound=loud",
      "theme=light\" onload=\"x", "theme=%6Cight", "=light&&scanlines"
    ].each do |value|
      assert_equal defaults, UiPreferences.from_cookie(value), value.inspect
    end
  end

  test "the HTML class only ever contains known class names" do
    preferences = UiPreferences.from_cookie("theme=light<script>&scanlines=on")

    assert_equal "theme-dark scanlines", preferences.html_class
  end
end
