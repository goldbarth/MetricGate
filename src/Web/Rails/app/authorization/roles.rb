# Keycloak realm role names and role sets, identical to Bff.Auth.Roles (and Plans.Api.Auth.Roles).
# Rails is the single enforcement point for admin authorization (plan decision 1, ADR-014), so it
# gates on the same roles the BFF did. The sets map to Bff.Auth.Roles as
# ROOT_ADMIN_ONLY = RootAdminOnly, TENANT_ADMIN = TenantAdmin, RESELLER_OR_ABOVE = ResellerOrAbove.
module Roles
  ROOT_ADMIN = "root-admin".freeze
  RESELLER_ADMIN = "reseller-admin".freeze
  CUSTOMER_ADMIN = "customer-admin".freeze

  # Root-admin only.
  ROOT_ADMIN_ONLY = [ ROOT_ADMIN ].freeze

  # Roles allowed to act as a tenant admin.
  TENANT_ADMIN = [ ROOT_ADMIN, RESELLER_ADMIN, CUSTOMER_ADMIN ].freeze

  # Roles allowed to act from the reseller tier upward.
  RESELLER_OR_ABOVE = [ ROOT_ADMIN, RESELLER_ADMIN ].freeze
end
