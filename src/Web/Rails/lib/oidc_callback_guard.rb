# Rack middleware around OmniAuth that turns unexpected exceptions in the OIDC callback into the
# login error page (SessionsController#failure) instead of a 500 with a stack trace.
#
# OmniAuth reports the errors it knows (IdP error, state mismatch, rejected code exchange) through
# on_failure. This covers the rest, such as an unreachable token endpoint or an ID token that fails
# verification. Only the error class is logged; messages may contain token material.
# Session store outages keep propagating so that they surface as the Unavailable state.
class OidcCallbackGuard
  def initialize(app, callback_path:)
    @app = app
    @callback_path = callback_path
  end

  def call(env)
    @app.call(env)
  rescue Redis::BaseConnectionError
    raise
  rescue StandardError => error
    raise unless env["PATH_INFO"] == @callback_path

    Rails.logger.warn("OIDC callback failed: #{error.class}")
    env["omniauth.error.type"] = :callback_error
    SessionsController.action(:failure).call(env)
  end
end
