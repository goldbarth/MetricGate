module ApplicationHelper
  # Display preferences of this request, read from the plain preference cookie (#259).
  def ui_preferences
    @ui_preferences ||= UiPreferences.from_cookie(cookies[UiPreferences::COOKIE_NAME])
  end
end
