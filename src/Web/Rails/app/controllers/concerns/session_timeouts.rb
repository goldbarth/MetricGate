# Enforces the idle and absolute session timeouts (plan decision 7).
#
# A session is invalid when it has seen no request for longer than the idle timeout, or when its
# login is older than the absolute timeout regardless of activity. An invalid session is deleted
# in Redis and the user is redirected to login. Sessions without a recorded start are not
# subject to timeouts.
module SessionTimeouts
  extend ActiveSupport::Concern

  STARTED_AT = "session_started_at".freeze
  LAST_SEEN_AT = "session_last_seen_at".freeze

  included do
    before_action :enforce_session_timeouts
  end

  private

  # Starts both timeout clocks. Called once the user has logged in.
  def start_session_timeouts
    now = Time.current.to_i
    session[STARTED_AT] = now
    session[LAST_SEEN_AT] = now
  end

  def enforce_session_timeouts
    started_at = session[STARTED_AT]
    return if started_at.nil?

    now = Time.current.to_i
    if session_expired?(now, started_at, session[LAST_SEEN_AT] || started_at)
      reset_session
      redirect_to login_path, status: :see_other
    else
      session[LAST_SEEN_AT] = now
    end
  end

  def session_expired?(now, started_at, last_seen_at)
    timeouts = Rails.configuration.x.session_timeouts
    now - last_seen_at > timeouts.idle.to_i || now - started_at > timeouts.absolute.to_i
  end
end
