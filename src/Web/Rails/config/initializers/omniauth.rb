# OIDC login against the Keycloak client metricgate-web (plan: "Stack" and Phase 2 "Auth and session").
#
# Authorization Code flow with PKCE (S256), state and nonce. The code is exchanged server-side;
# SessionsController stores the tokens only in the Redis session and rotates the session ID.
# The request phase (/auth/openid_connect) accepts only POST with a valid Rails CSRF token
# (omniauth-rails_csrf_protection); GET does not start the flow.
#
# Environment:
#   OIDC_ISSUER         Realm issuer; must be identical for browser and container
#                       (default http://keycloak:8080/realms/metricgate, see README "/etc/hosts")
#   OIDC_CLIENT_ID      Keycloak client (default metricgate-web)
#   OIDC_CLIENT_SECRET  Client secret; without it Keycloak rejects the code exchange (login error page)
#   OIDC_REDIRECT_URI   Registered redirect URI (default https://localhost:7004/auth/openid_connect/callback)
#   OIDC_POST_LOGOUT_REDIRECT_URI
#                       Registered post-logout redirect URI for RP-initiated logout (default https://localhost:7004/)

oidc = Rails.application.config.x.oidc
oidc.issuer = ENV.fetch("OIDC_ISSUER", "http://keycloak:8080/realms/metricgate")
oidc.client_id = ENV.fetch("OIDC_CLIENT_ID", "metricgate-web")
oidc.client_secret = ENV["OIDC_CLIENT_SECRET"].presence
oidc.redirect_uri = ENV.fetch("OIDC_REDIRECT_URI", "https://localhost:7004/auth/openid_connect/callback")
oidc.callback_path = "/auth/openid_connect/callback"
oidc.post_logout_redirect_uri = ENV.fetch("OIDC_POST_LOGOUT_REDIRECT_URI", "https://localhost:7004/")

# OpenID Connect discovery builds the well-known URL with HTTPS unless told otherwise. The compose
# issuer is plain HTTP on the internal network, so discovery must use the issuer's scheme.
SWD.url_builder = URI::HTTP if URI(oidc.issuer).scheme == "http"

OmniAuth.config.logger = Rails.logger
# Fixed host from the registered redirect URI instead of the forgeable Host header.
OmniAuth.config.full_host = URI.join(oidc.redirect_uri, "/").to_s.chomp("/")
# Failures render the error page in every environment instead of raising in development.
OmniAuth.config.failure_raise_out_environments = []
OmniAuth.config.on_failure = ->(env) { SessionsController.action(:failure).call(env) }

Rails.application.config.middleware.use OmniAuth::Builder do
  provider :openid_connect,
    name: :openid_connect,
    issuer: oidc.issuer,
    discovery: true,
    response_type: :code,
    scope: %i[openid profile email],
    pkce: true,
    send_nonce: true,
    client_options: {
      identifier: oidc.client_id,
      secret: oidc.client_secret,
      redirect_uri: oidc.redirect_uri
    }
end

# Callback errors the strategy does not turn into an OmniAuth failure (an unreachable IdP, an ID token
# that fails verification) render the same error page instead of a stack trace.
Rails.application.config.middleware.insert_before OmniAuth::Builder, OidcCallbackGuard,
  callback_path: oidc.callback_path
