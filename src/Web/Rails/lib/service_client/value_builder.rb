require "json"

class ServiceClient
  # Turns a JSON response body into immutable value types (plan Phase 2 "Return values as immutable
  # value types"), so views and components never receive raw hashes from a service.
  #
  # A JSON object becomes an instance of the given Data class, a JSON array a frozen array of them.
  # camelCase keys map to snake_case members; keys without a member are dropped. Nested values are
  # deep-frozen; a client that exposes nested objects converts them to their own Data types.
  #
  # A body that is not JSON raises Unavailable (for example an HTML page from a proxy). A JSON body
  # that does not match the type (a missing member, or neither object nor array) raises the base
  # ServiceClient::Error. Neither message contains the body.
  module ValueBuilder
    module_function

    def from_json(type, body)
      return if body.blank?

      build(type, parse(body))
    end

    def build(type, payload)
      case payload
      when Array then payload.map { |item| build(type, item) }.freeze
      when Hash then instantiate(type, attributes(type, payload))
      else raise Error, "Response for #{type} is not a JSON object or array: #{payload.class}"
      end
    end

    def parse(body)
      JSON.parse(body)
    rescue JSON::ParserError
      raise Unavailable, "Service returned a body that is not JSON"
    end

    def instantiate(type, attributes)
      missing = type.members - attributes.keys
      raise Error, "Response for #{type} lacks members: #{missing.join(", ")}" if missing.any?

      type.new(**attributes)
    end

    def attributes(type, payload)
      members = type.members
      payload.each_with_object({}) do |(key, value), attributes|
        member = key.to_s.underscore.to_sym
        attributes[member] = deep_freeze(value) if members.include?(member)
      end
    end

    def deep_freeze(value)
      case value
      when Hash then value.to_h { |key, nested| [ key.dup.freeze, deep_freeze(nested) ] }.freeze
      when Array then value.map { |nested| deep_freeze(nested) }.freeze
      else value.freeze
      end
    end

    private_class_method :parse, :instantiate, :attributes, :deep_freeze
  end
end
