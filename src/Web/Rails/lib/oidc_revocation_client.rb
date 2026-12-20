# Revokes a refresh token at the Keycloak revocation endpoint (RFC 7009) during logout (#250).
#
# Built on ServiceClient: explicit timeouts, traceparent and request ID, one log line per attempt.
# The token and the client secret travel only in the form body, which ServiceClient never logs.
# The POST is sent once; non-2xx responses, timeouts and connection errors raise a ServiceClient::Error.
class OidcRevocationClient < ServiceClient
  # The endpoint URL is absolute (from discovery), so the connection needs no base URL.
  SETTINGS = Settings.new(base_url: nil, open_timeout: 2, read_timeout: 5, retries: 0, retry_backoff: 0)
  FORM_HEADERS = { "Content-Type" => "application/x-www-form-urlencoded" }.freeze

  def initialize(client_id:, client_secret:, settings: SETTINGS, logger: Rails.logger)
    super(settings, logger: logger)
    @client_id = client_id
    @client_secret = client_secret
  end

  def revoke_refresh_token(endpoint, refresh_token)
    form = {
      token: refresh_token,
      token_type_hint: "refresh_token",
      client_id: @client_id,
      client_secret: @client_secret
    }.compact
    post(endpoint, body: URI.encode_www_form(form), headers: FORM_HEADERS)
  end
end
