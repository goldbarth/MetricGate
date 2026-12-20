# Requires a logged-in user for every action unless a controller skips :require_login.
#
# The session holds the user (OidcIdentity) and the OIDC tokens. Both live only in the Redis
# session; the tokens are never exposed to views.
#
# Every authenticated request validates the session with an access token that is refreshed just in
# time (TokenRefresh, #249). Outgoing calls that need the user's access token use
# #current_access_token, which refreshes the same way.
module Authentication
  extend ActiveSupport::Concern

  USER = "user".freeze
  TOKENS = TokenRefresh::TOKENS

  included do
    before_action :require_login
    helper_method :current_user

    rescue_from TokenRefresh::SessionEnded, with: :end_session_after_failed_refresh
    rescue_from TokenRefresh::Unavailable, with: :render_token_refresh_unavailable
  end

  private

  def current_user
    return @current_user if defined?(@current_user)

    @current_user = OidcIdentity.from_session(session[USER])
  end

  def require_login
    return redirect_to login_path, status: :see_other unless current_user

    current_access_token
  end

  # The user's access token, refreshed first if it has expired or expires within the margin.
  # Raises TokenRefresh::SessionEnded or TokenRefresh::Unavailable, handled below.
  def current_access_token
    tokens = session[TOKENS]
    fresh = TokenRefresh.call(tokens, session_key: session_redis_key)
    session[TOKENS] = fresh unless fresh == tokens
    fresh.fetch("access_token")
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

  # The redirect also serves Turbo: a form submission follows it as a page visit, and the login page
  # requests a full-page reload when it is loaded into a Turbo frame (sessions/new).
  def end_session_after_failed_refresh
    reset_session
    @current_user = nil
    redirect_to login_path, status: :see_other
  end

  # Rendered without the layout, like the Redis Unavailable state. The session is kept.
  def render_token_refresh_unavailable(error)
    Rails.logger.warn("Token refresh unavailable: #{error.message}")
    render "errors/unavailable", status: :service_unavailable, layout: false
  end

  def session_redis_key
    RedisSessionStore.redis_key(Rails.application.config.session_options.fetch(:key_prefix), session.id)
  end
end
