# Service clients for Plans, Usage and Enforcement (plan Phase 2 "Service clients (foundation)").
#
# Environment:
#   INTERNAL_JWT_SECRET                 `web` issuer key (Internal:Keys:web in Plans and Usage); required at boot
#   <SERVICE>_API_URL                   Base URL, SERVICE = PLANS, USAGE or ENFORCEMENT
#   <SERVICE>_OPEN_TIMEOUT_SECONDS      Connect timeout (default 2)
#   <SERVICE>_READ_TIMEOUT_SECONDS      Read timeout (default 5)
#   <SERVICE>_GET_RETRIES               Retries for GET requests after a timeout or connection error (default 2)
#   <SERVICE>_RETRY_BACKOFF_SECONDS     Wait before the first retry, doubled per retry (default 0.1)

# SECRET_KEY_BASE_DUMMY is set only for assets:precompile during the image build, which calls no service.
if ENV["INTERNAL_JWT_SECRET"].blank? && !ENV.key?("SECRET_KEY_BASE_DUMMY")
  raise InternalJwt::MissingSigningKey,
    "INTERNAL_JWT_SECRET is not set: Rails signs Internal JWTs for Plans and Usage with the web issuer key " \
    "(Internal:Keys:web). Set it to that key to start the app."
end

Rails.application.config.x.internal_jwt.signing_key = ENV["INTERNAL_JWT_SECRET"]

Rails.application.config.x.service_clients = {
  plans: ServiceClient::Settings.from_env("PLANS"),
  usage: ServiceClient::Settings.from_env("USAGE"),
  enforcement: ServiceClient::Settings.from_env("ENFORCEMENT")
}.freeze
