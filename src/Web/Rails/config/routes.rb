Rails.application.routes.draw do
  # Define your application routes per the DSL in https://guides.rubyonrails.org/routing.html

  # Reveal health status on /up that returns 200 if the app boots with no exceptions, otherwise 500.
  # Can be used by load balancers and uptime monitors to verify that the app is live.
  get "up" => "rails/health#show", as: :rails_health_check

  get "login" => "sessions#new", as: :login
  # POST /auth/openid_connect (the request phase) is handled by the OmniAuth middleware.
  # Keycloak returns with GET; OmniAuth validates state, nonce and PKCE before this action runs.
  get "auth/openid_connect/callback" => "sessions#create", as: :oidc_callback
  # Logout changes state, so it is not routed for GET (#250).
  delete "logout" => "sessions#destroy", as: :logout

  # Component previews (test/components/previews) in development only; the gem is in the development group (#262).
  mount Lookbook::Engine, at: "/lookbook" if Rails.env.development?

  # Render dynamic PWA files from app/views/pwa/* (remember to link manifest in application.html.erb)
  # get "manifest" => "rails/pwa#manifest", as: :pwa_manifest
  # get "service-worker" => "rails/pwa#service_worker", as: :pwa_service_worker

  # Defines the root path route ("/")
  root "home#show"
end
