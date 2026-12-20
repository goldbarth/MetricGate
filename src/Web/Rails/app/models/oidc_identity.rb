# The logged-in user as stored in the session: Keycloak subject, MetricGate realm roles and tenant.
#
# Built at login from the verified ID token (subject, tenant_id) and the verified access token
# (realm_access.roles; Keycloak's "roles" scope maps realm roles into the access token only).
# Roles other than the three MetricGate admin roles are dropped.
class OidcIdentity < Data.define(:user_id, :roles, :tenant_id)
  class InvalidClaims < StandardError; end

  ROLES = %w[root-admin reseller-admin customer-admin].freeze

  def self.from_claims(id_token_claims:, access_token_claims:)
    user_id = id_token_claims["sub"].presence
    raise InvalidClaims, "ID token has no subject" if user_id.nil?

    realm_roles = Array(access_token_claims.dig("realm_access", "roles"))
    new(user_id: user_id, roles: realm_roles & ROLES, tenant_id: id_token_claims["tenant_id"].presence)
  end

  def self.from_session(data)
    return if data.blank?

    new(user_id: data.fetch("id"), roles: Array(data["roles"]), tenant_id: data["tenant_id"])
  end

  def to_session
    { "id" => user_id, "roles" => roles, "tenant_id" => tenant_id }
  end
end
