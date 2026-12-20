require "json"

class ServiceClient
  # Turns a JSON response body into immutable value types (plan Phase 2 "Return values as immutable
  # value types"), so views and components never receive raw hashes from a service.
  #
  # A JSON object becomes an instance of the given Data class, a JSON array a frozen array of them.
  # camelCase keys map to snake_case members; keys without a member are dropped, and a missing member
  # raises ArgumentError (a contract mismatch). Nested values are deep-frozen; a client that exposes
  # nested objects converts them to their own Data types.
  module ValueBuilder
    module_function

    def from_json(type, body)
      return if body.blank?

      build(type, JSON.parse(body))
    end

    def build(type, payload)
      case payload
      when Array then payload.map { |item| build(type, item) }.freeze
      when Hash then type.new(**attributes(type, payload))
      else raise ArgumentError, "Expected a JSON object or array for #{type}, got #{payload.class}"
      end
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

    private_class_method :attributes, :deep_freeze
  end
end
