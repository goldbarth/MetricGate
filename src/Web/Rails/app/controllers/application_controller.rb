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
  include Pundit::Authorization

  # Every action authorizes through a Pundit policy (plan Phase 3, #257); an action that does not
  # raises Pundit::AuthorizationNotPerformedError. Only the unauthenticated endpoints skip this, each
  # with skip_after_action and a comment; test/controllers/authorization_coverage_test.rb holds the list.
  after_action :verify_authorized

  rescue_from Redis::BaseConnectionError, with: :render_session_store_unavailable

  # Central UI behaviour for service client errors (plan Phase 2 "ProblemDetails mapping").
  # Forms rescue ServiceClient::ValidationError themselves to show the errors at the field;
  # the handler here is the fallback for actions without a form.
  # The views in app/views/errors render the states with StateViewComponent (#262).
  #
  # Rails checks rescue_from handlers from the last declared to the first, so the catch-all for the
  # base class must stay first: declared below the subclasses, it would catch all of them.
  rescue_from ServiceClient::Error, with: :render_unexpected_service_error
  rescue_from ServiceClient::ValidationError, with: :render_validation_error
  rescue_from ServiceClient::Unauthenticated, with: :end_session_after_service_rejection
  rescue_from ServiceClient::Forbidden, with: :render_forbidden
  rescue_from ServiceClient::NotFound, with: :render_not_found
  rescue_from ServiceClient::Conflict, with: :render_conflict
  rescue_from ServiceClient::Unavailable, with: :render_service_unavailable

  # A denied action is a 403 before the action sends anything to Plans or Usage.
  rescue_from Pundit::NotAuthorizedError, with: :render_authorization_denied

  private

  # The policies' view of the caller; the subtree is resolved lazily, at most once per request.
  def pundit_user
    @authorization_context ||= AuthorizationContext.new(current_user, resolver: SubtreeResolver.new)
  end

  # Logs the policy and query only, never the target or session data.
  def render_authorization_denied(error)
    Rails.logger.warn("Authorization denied: #{error.policy.class.name}##{error.query}")
    render "errors/forbidden", status: :forbidden
  end

  # Statuses outside the mapping table and responses that do not match the expected value type.
  def render_unexpected_service_error(error)
    log_service_error(error)
    render "errors/unexpected", status: :internal_server_error
  end

  # Forms show #errors at the field and ProblemDetails `detail` when #errors is empty.
  def render_validation_error(error)
    log_service_error(error)
    @field_errors = error.errors
    @detail = error.detail
    render "errors/validation_error", status: :unprocessable_content
  end

  # A service rejected the user's token: delete the session in Redis and log in again.
  def end_session_after_service_rejection(error)
    log_service_error(error)
    reset_session
    redirect_to login_path, status: :see_other
  end

  def render_forbidden(error)
    log_service_error(error)
    render "errors/forbidden", status: :forbidden
  end

  def render_not_found(error)
    log_service_error(error)
    render "errors/not_found", status: :not_found
  end

  def render_conflict(error)
    log_service_error(error)
    @detail = error.detail
    render "errors/conflict", status: :conflict
  end

  def render_service_unavailable(error)
    log_service_error(error)
    render "errors/unavailable", status: :service_unavailable, layout: false
  end

  # Logs only the error class and its message (status or transport error class), never the body.
  def log_service_error(error)
    Rails.logger.warn("Service client error: #{error.class.name}: #{error.message}")
  end

  # Rendered without the layout: the layout reads the session for the CSRF meta tags.
  def render_session_store_unavailable(error)
    Rails.logger.warn("Session store unavailable: #{error.class}")
    render "errors/unavailable", status: :service_unavailable, layout: false
  end
end
