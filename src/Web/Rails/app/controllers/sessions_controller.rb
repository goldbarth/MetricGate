# OIDC login (#248) and logout (#250). The request phase (POST /auth/openid_connect) and the code exchange
# run in the OmniAuth middleware (config/initializers/omniauth.rb); this controller handles the outcome.
class SessionsController < ApplicationController
  skip_before_action :require_login
  # Unauthenticated endpoints, so there is no caller to authorize (#257): the login page, the OIDC
  # callback and failure (the request phase runs in the OmniAuth middleware) and logout, which must end
  # any session, including one whose user may do nothing else.
  skip_after_action :verify_authorized
  # The callback replaces the session anyway; an expired pre-login session must not abort the login.
  # Logout of an expired session still revokes its refresh token and ends the Keycloak session.
  skip_before_action :enforce_session_timeouts, only: %i[create destroy]
  # Failures can arrive on the POST request phase (for example a missing CSRF token); the page only renders.
  skip_forgery_protection only: :failure

  FAILURE_MESSAGES = {
    "csrf_detected" => "The sign-in request could not be verified.",
    "authenticity_error" => "The sign-in request could not be verified.",
    "ActionController::InvalidAuthenticityToken" => "The sign-in request could not be verified.",
    "access_denied" => "Sign-in was cancelled."
  }.freeze
  DEFAULT_FAILURE_MESSAGE = "Sign-in could not be completed.".freeze

  def new
  end

  def create
    auth = request.env["omniauth.auth"]
    return render_failure(:missing_auth) if auth.blank?

    identity = OidcIdentity.from_claims(
      id_token_claims: auth.extra.raw_info.to_h.stringify_keys,
      access_token_claims: AccessTokenClaims.verify(auth.credentials.token)
    )
    establish_session(identity, tokens_from(auth.credentials))
    redirect_to root_path, status: :see_other
  rescue AccessTokenClaims::InvalidToken, OidcIdentity::InvalidClaims => error
    Rails.logger.warn("OIDC login rejected: #{error.class}")
    render_failure(:invalid_token)
  end

  # DELETE /logout with a CSRF token. Revokes the refresh token, deletes the session in Redis, expires
  # the cookie and sends the browser to the Keycloak end-session endpoint (RP-initiated logout).
  # A failed revocation is logged by OidcLogout and does not stop the local logout.
  def destroy
    return end_session_and_redirect(login_path) unless current_user

    tokens = session[Authentication::TOKENS].to_h
    logout = OidcLogout.new
    logout.revoke(tokens["refresh_token"])
    end_session_and_redirect(logout.end_session_url(id_token_hint: tokens["id_token"]))
  end

  def failure
    error_type = request.env["omniauth.error.type"].to_s
    Rails.logger.warn("OIDC login failed: #{error_type.first(64).inspect}")
    render_failure(error_type)
  end

  private

  def end_session_and_redirect(destination)
    end_session
    redirect_to destination, allow_other_host: true, status: :see_other
  end

  def tokens_from(credentials)
    {
      "access_token" => credentials.token,
      "refresh_token" => credentials.refresh_token,
      "id_token" => credentials.id_token,
      "expires_at" => (Time.current.to_i + credentials.expires_in.to_i if credentials.expires_in)
    }
  end

  def render_failure(error_type)
    @message = FAILURE_MESSAGES.fetch(error_type.to_s, DEFAULT_FAILURE_MESSAGE)
    render :failure, status: :unauthorized
  end
end
