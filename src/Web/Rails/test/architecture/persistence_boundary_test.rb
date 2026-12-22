require "test_helper"
require_relative "../support/source_scan"

# Rails owns no business data (ARCHITECTURE.md, Target Architecture; plan "Stack"): no database, no
# Active Record, no Active Storage, Action Text or Action Mailbox, no Solid Queue, Solid Cache or
# Solid Cable (#290). Re-enabling one of them in config/application.rb or the Gemfile fails this test.
class PersistenceBoundaryTest < ActiveSupport::TestCase
  FORBIDDEN_FRAMEWORKS = %w[ActiveRecord ActiveStorage ActionText ActionMailbox SolidQueue SolidCache SolidCable].freeze
  # Files of the framework gems themselves, not of instrumentation gems such as
  # opentelemetry-instrumentation-active_record, which load without the framework.
  FORBIDDEN_FEATURE = %r{/(?:activerecord|activestorage|actiontext|actionmailbox|solid_queue|solid_cache|solid_cable)(?:-[^/]+)?/lib/}

  # Database adapters and other persistence libraries. activerecord itself stays in Gemfile.lock as a
  # dependency of the rails gem; that it is never loaded is checked at runtime.
  FORBIDDEN_GEMS = %w[
    pg mysql2 sqlite3 trilogy tiny_tds ruby-oci8 sequel mongo mongoid
    solid_queue solid_cache solid_cable
  ].freeze
  FORBIDDEN_GEM_PATTERN = /\Aactiverecord-.*(?:adapter|jdbc)/

  test "no persistence framework railtie is loaded" do
    railties = Rails.application.railties.map { |railtie| railtie.class.name }

    assert_empty railties.select { |name| forbidden_framework?(name) }
  end

  test "no persistence framework constant is defined" do
    assert_empty FORBIDDEN_FRAMEWORKS.select { |name| Object.const_defined?(name, false) }
  end

  test "no persistence framework file is loaded" do
    assert_empty $LOADED_FEATURES.grep(FORBIDDEN_FEATURE)
  end

  test "there is no database configuration" do
    assert_empty Dir.glob("config/database.yml*", base: Rails.root)
  end

  test "Gemfile.lock contains no database adapter or Solid gem" do
    assert_empty forbidden_gems(Rails.root.join("Gemfile.lock").read)
  end

  test "the checks recognise persistence frameworks, files and gems" do
    assert forbidden_framework?("ActiveRecord::Railtie")
    assert forbidden_framework?("SolidCache::Engine")
    assert_not forbidden_framework?("ActionController::Railtie")
    assert_match FORBIDDEN_FEATURE, "/gems/activerecord-8.1.4.1/lib/active_record/railtie.rb"
    assert_match FORBIDDEN_FEATURE, "/gems/activestorage-8.1.4.1/lib/active_storage.rb"
    assert_no_match FORBIDDEN_FEATURE, "/gems/activemodel-8.1.4.1/lib/active_model/railtie.rb"
    assert_no_match FORBIDDEN_FEATURE, "/gems/opentelemetry-instrumentation-active_record-0.13.0/lib/opentelemetry/instrumentation/active_record.rb"

    lockfile = Rails.root.join("Gemfile.lock").read
    with_adapters = lockfile.sub(/^    rails \(/, "    pg (1.6.2)\n    activerecord-postgis-adapter (11.0.0)\n    solid_queue (1.2.0)\n    rails (")
    assert_equal %w[activerecord-postgis-adapter pg solid_queue], forbidden_gems(with_adapters)
  end

  private

  def forbidden_framework?(name)
    FORBIDDEN_FRAMEWORKS.any? { |framework| SourceScan.under?(name.to_s, framework) }
  end

  def forbidden_gems(lockfile)
    Bundler::LockfileParser.new(lockfile).specs.map(&:name).uniq.sort
      .select { |name| FORBIDDEN_GEMS.include?(name) || name.match?(FORBIDDEN_GEM_PATTERN) }
  end
end
