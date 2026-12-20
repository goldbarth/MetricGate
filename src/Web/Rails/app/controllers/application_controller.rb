class ApplicationController < ActionController::Base
  # Only allow modern browsers supporting webp images, web push, badges, import maps, CSS nesting, and CSS :has.
  allow_browser versions: :modern

  # Changes to the importmap will invalidate the etag for HTML responses
  stale_when_importmap_changes

  # Mutating requests (POST, PATCH, PUT, DELETE) without a valid CSRF token are rejected with 422.
  protect_from_forgery with: :exception

  # The service clients forward the request ID as X-Request-Id.
  prepend_before_action { Current.request_id = request.request_id }

  include SessionTimeouts
  include Authentication

  rescue_from Redis::BaseConnectionError, with: :render_session_store_unavailable

  private

  # Rendered without the layout: the layout reads the session for the CSRF meta tags.
  def render_session_store_unavailable(error)
    Rails.logger.warn("Session store unavailable: #{error.class}")
    render "errors/unavailable", status: :service_unavailable, layout: false
  end
end
