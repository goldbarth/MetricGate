require "json"

class ServiceClient
  # RFC 9457 ProblemDetails of a failed response. A body that is not a ProblemDetails JSON object
  # yields a Problem with only the status, so the response still maps by status code.
  Problem = Data.define(:status, :title, :detail, :errors) do
    def self.empty = new(status: nil, title: nil, detail: nil, errors: {}.freeze)

    def self.from_response(status, body)
      document = parse(body)
      new(
        status: status,
        title: string(document["title"]),
        detail: string(document["detail"]),
        errors: field_errors(document["errors"])
      )
    end

    def self.parse(body)
      document = body.is_a?(String) && body.present? ? JSON.parse(body) : nil
      document.is_a?(Hash) ? document : {}
    rescue JSON::ParserError
      {}
    end

    def self.string(value)
      value.is_a?(String) ? value.dup.freeze : nil
    end

    # ValidationProblemDetails `errors`: field name => list of messages. Keys are snake_case symbols,
    # like the members ValueBuilder derives from response bodies: "tenantId" and "TenantId" become :tenant_id.
    def self.field_errors(errors)
      return {}.freeze unless errors.is_a?(Hash)

      errors.to_h do |field, messages|
        [ field.to_s.underscore.to_sym, Array(messages).map { |message| message.to_s.dup.freeze }.freeze ]
      end.freeze
    end

    private_class_method :parse, :string, :field_errors
  end
end
