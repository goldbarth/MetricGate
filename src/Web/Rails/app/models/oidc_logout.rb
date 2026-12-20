# Keycloak side of the logout (#250): refresh token revocation and the RP-initiated logout URL.
#
# Both endpoints come from OIDC discovery. Keycloak failures never block the local logout: they are
# logged with the error class or HTTP status only, never with token content, and the caller still
# deletes the session and redirects.
class OidcLogout
  def initialize(oidc_config: Rails.configuration.x.oidc, logger: Rails.logger)
    @issuer = oidc_config.issuer
    @client_id = oidc_config.client_id
    @client_secret = oidc_config.client_secret
    @post_logout_redirect_uri = oidc_config.post_logout_redirect_uri
    @logger = logger
  end

  # Returns true when Keycloak confirmed the revocation, false after logging why it did not.
  def revoke(refresh_token)
    return false if refresh_token.blank?

    endpoint = provider_config&.raw&.dig(:revocation_endpoint)
    return revocation_failed("no revocation endpoint") if endpoint.blank?

    revocation_client.revoke_refresh_token(endpoint, refresh_token)
    true
  rescue ServiceClient::Error => error
    # Non-2xx responses, timeouts and connection errors (ProblemDetailsMapping, #252). Transport
    # errors are logged by their Faraday class, the cause of the mapped error.
    revocation_failed(error.status ? "HTTP #{error.status}" : (error.cause || error).class.name)
  end

  # The end-session endpoint with id_token_hint and post_logout_redirect_uri. Without discovery the
  # browser goes straight to the post-logout URI; the local session is gone either way.
  def end_session_url(id_token_hint:)
    endpoint = provider_config&.end_session_endpoint
    return @post_logout_redirect_uri if endpoint.blank?

    uri = URI(endpoint)
    params = URI.decode_www_form(uri.query.to_s) + {
      id_token_hint: id_token_hint,
      post_logout_redirect_uri: @post_logout_redirect_uri,
      client_id: @client_id
    }.compact.to_a
    uri.query = URI.encode_www_form(params)
    uri.to_s
  end

  def inspect
    "#<#{self.class.name}>"
  end

  private

  def provider_config
    return @provider_config if defined?(@provider_config)

    @provider_config = OpenIDConnect::Discovery::Provider::Config.discover!(@issuer)
  rescue OpenIDConnect::Discovery::DiscoveryFailed => error
    @logger.warn("OIDC logout: discovery failed: #{error.class}")
    @provider_config = nil
  end

  def revocation_client
    OidcRevocationClient.new(client_id: @client_id, client_secret: @client_secret, logger: @logger)
  end

  def revocation_failed(reason)
    @logger.warn("OIDC logout: refresh token revocation failed: #{reason}")
    false
  end
end
