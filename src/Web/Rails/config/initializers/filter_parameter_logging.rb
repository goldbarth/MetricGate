# Be sure to restart your server when you modify this file.

# Configure parameters to be partially matched (e.g. passw matches password) and filtered from the log file.
# Use this to limit dissemination of sensitive information.
# See the ActiveSupport::ParameterFilter documentation for supported notations and behaviors.
Rails.application.config.filter_parameters += [
  :passw, :email, :secret, :token, :_key, :crypt, :salt, :certificate, :otp, :ssn, :cvv, :cvc
]

# OIDC and OAuth values. code and state match exactly so that keys such as country_code stay readable.
Rails.application.config.filter_parameters += [
  /\Acode\z/i, /\Astate\z/i,
  :id_token, :refresh_token, :access_token, :client_secret
]
