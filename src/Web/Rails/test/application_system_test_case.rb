require "test_helper"
require "capybara/cuprite"

class ApplicationSystemTestCase < ActionDispatch::SystemTestCase
  # A cold Chrome start on a CI runner can exceed Ferrum's 10 s default (#310).
  driven_by :cuprite, screen_size: [ 1400, 1400 ], options: { process_timeout: 30 }
end
