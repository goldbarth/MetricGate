# Content Security Policy for every HTML response (#264, plan "Frontend security").
# See https://guides.rubyonrails.org/security.html#content-security-policy-header
#
# - script-src: same origin plus a per-request nonce. javascript_importmap_tags puts the nonce on the
#   importmap, the module preloads and the inline module import; javascript_tag adds it automatically
#   (nonce_auto). csp_meta_tag hands the nonce to Turbo. No 'unsafe-inline', no 'unsafe-eval'.
# - style-src: same origin plus the nonce, which Turbo sets on its progress bar <style>. Inline style
#   attributes are blocked.
# - form-action: same origin and the Keycloak origin. The login POST and the logout DELETE answer with a
#   redirect to Keycloak, and browsers apply form-action to that redirect as well.
# - No reporting endpoint (out of scope for #264).
#
# A Turbo Drive visit keeps the policy of the last full page load but takes over the csp-nonce meta tag of
# the visited page, so an inline <script> in the body of a visited page would not run. Put JavaScript in
# importmap modules and Stimulus controllers instead of inline scripts.

Rails.application.configure do
  # Origin of the OIDC issuer, resolved per request: config.x.oidc is set later by omniauth.rb.
  keycloak_origin = -> { URI(Rails.configuration.x.oidc.issuer).origin }

  config.content_security_policy do |policy|
    policy.default_src     :self
    policy.script_src      :self
    policy.style_src       :self
    policy.img_src         :self
    policy.font_src        :self
    policy.connect_src     :self
    policy.object_src      :none
    policy.base_uri        :self
    policy.frame_ancestors :none
    policy.form_action     :self, keycloak_origin
  end

  # A new random nonce per request; the session ID would put the session cookie value into the HTML.
  config.content_security_policy_nonce_generator = ->(_request) { SecureRandom.base64(16) }
  config.content_security_policy_nonce_directives = %w[script-src style-src]
  config.content_security_policy_nonce_auto = true
end
