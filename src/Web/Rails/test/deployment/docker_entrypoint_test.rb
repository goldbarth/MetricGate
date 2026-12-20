require "test_helper"
require "open3"
require "openssl"
require "securerandom"
require "tmpdir"

class DockerEntrypointTest < ActiveSupport::TestCase
  setup do
    @directory = Dir.mktmpdir
    @entrypoint = Rails.root.join("bin/docker-entrypoint").to_s
    @env = {
      "PATH" => "#{@directory}:#{ENV.fetch("PATH")}",
      "TMPDIR" => @directory,
      "RAILS_HTTPS_CERT_PATH" => File.join(@directory, "aspnetapp.pfx"),
      "RAILS_HTTPS_CERT_PASSWORD" => SecureRandom.hex,
      "SECRET_KEY_BASE" => SecureRandom.hex(64)
    }

    File.write(File.join(@directory, "bundle"), <<~SH, perm: 0o700)
      #!/bin/sh
      test "$*" = "exec puma" && test -z "${RAILS_HTTPS_CERT_PASSWORD+x}" || exit 1
      printf '%s\\n' "$PUMA_TLS_DIR"
    SH
  end

  teardown do
    FileUtils.remove_entry(@directory)
  end

  test "converts the mounted certificate to private PEM files before starting Puma" do
    certificate = export_certificate

    output, errors, status = Open3.capture3(@env, @entrypoint, "puma-tls")

    assert status.success?, errors
    directory = output.strip
    assert_equal 0o700, File.stat(directory).mode & 0o777
    cert_path = File.join(directory, "cert.pem")
    key_path = File.join(directory, "key.pem")
    assert_equal 0o600, File.stat(key_path).mode & 0o777
    assert_equal certificate.to_der, OpenSSL::X509::Certificate.new(File.read(cert_path)).to_der
    assert certificate.check_private_key(OpenSSL::PKey.read(File.read(key_path)))
  end

  test "missing mounted certificate exits before starting Puma" do
    assert_startup_error "cannot read the dev certificate"
  end

  test "incorrect certificate password exits before starting Puma" do
    export_certificate
    @env["RAILS_HTTPS_CERT_PASSWORD"] = SecureRandom.hex

    assert_startup_error "could not load the dev certificate"
  end

  test "production allows the HTTP health probe and redirects other HTTP requests" do
    probe = <<~RUBY
      require "rack/mock"
      request = Rack::MockRequest.new(Rails.application)
      abort "HTTP health probe failed" unless request.get("http://127.0.0.1:8080/up").status == 200
      abort "HTTPS health check failed" unless request.get("https://localhost:7004/up").status == 200

      response = request.get("http://127.0.0.1:8080/")
      abort "HTTP request was not redirected to HTTPS" unless response.redirect? &&
        response.headers.fetch("location").start_with?("https://")
    RUBY
    env = @env.merge("RAILS_ENV" => "production", "PUMA_TLS_DIR" => @directory)

    _, errors, status = Open3.capture3(env, Rails.root.join("bin/rails").to_s, "runner", probe)

    assert status.success?, errors
  end

  test "default Thruster command receives a runtime secret when none is supplied" do
    FileUtils.mkdir(File.join(@directory, "bin"))
    File.write(File.join(@directory, "bin/thrust"), <<~SH, perm: 0o700)
      #!/bin/sh
      test "$*" = "./bin/rails server" && test "${#SECRET_KEY_BASE}" -eq 128
    SH

    _, errors, status = Open3.capture3(@env.merge("SECRET_KEY_BASE" => nil), @entrypoint,
      "./bin/thrust", "./bin/rails", "server", chdir: @directory)

    assert status.success?, errors
  end

  private

  def assert_startup_error(message)
    output, errors, status = Open3.capture3(@env, @entrypoint, "puma-tls")

    assert_equal 1, status.exitstatus
    assert_empty output
    assert_includes errors, message
    refute_includes errors, @env.fetch("RAILS_HTTPS_CERT_PASSWORD")
  end

  def export_certificate
    key = OpenSSL::PKey::RSA.generate(2048)
    certificate = OpenSSL::X509::Certificate.new
    certificate.version = 2
    certificate.serial = 1
    certificate.subject = certificate.issuer = OpenSSL::X509::Name.parse("/CN=localhost")
    certificate.public_key = key.public_key
    certificate.not_before = Time.now
    certificate.not_after = Time.now + 3600
    certificate.sign(key, OpenSSL::Digest.new("SHA256"))

    bundle = OpenSSL::PKCS12.create(@env.fetch("RAILS_HTTPS_CERT_PASSWORD"), "localhost", key, certificate)
    File.binwrite(@env.fetch("RAILS_HTTPS_CERT_PATH"), bundle.to_der)
    certificate
  end
end
