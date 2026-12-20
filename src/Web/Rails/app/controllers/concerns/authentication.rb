# Requires a logged-in user for every action unless a controller skips :require_login.
#
# The session holds the user (OidcIdentity) and the OIDC tokens. Both live only in the Redis
# session; the tokens are never exposed to views.
module Authentication
  extend ActiveSupport::Concern

  USER = "user".freeze
  TOKENS = "oidc_tokens".freeze

  included do
    before_action :require_login
    helper_method :current_user
  end

  private

  def current_user
    return @current_user if defined?(@current_user)

    @current_user = OidcIdentity.from_session(session[USER])
  end

  def require_login
    redirect_to login_path, status: :see_other unless current_user
  end

  # Rotates the session ID (session fixation) and stores the user and tokens in the new session.
  # reset_session deletes the pre-login session in Redis, so its ID no longer resolves.
  def establish_session(identity, tokens)
    reset_session
    session[USER] = identity.to_session
    session[TOKENS] = tokens
    start_session_timeouts
    @current_user = identity
  end

  # Deletes the session in Redis and expires the session cookie. Skipping the session write keeps
  # the store from issuing a new, empty session in the same response.
  def end_session
    reset_session
    request.session_options[:skip] = true
    # The cookie name comes from the store configuration; Rack does not expose it in session_options.
    cookies.delete(Rails.application.config.session_options.fetch(:key),
                   secure: true, httponly: true, same_site: :lax)
    @current_user = nil
  end
end
