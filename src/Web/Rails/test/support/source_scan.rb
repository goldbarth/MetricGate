require "prism"

# Source scanning for the architecture tests (#290). Ruby files are parsed with Prism, so comments
# and strings never count as code.
module SourceScan
  # A node found in a file, reported as "path:line: snippet".
  Finding = Data.define(:path, :line, :snippet) do
    def to_s = "#{path}:#{line}: #{snippet}"
  end

  module_function

  # Ruby files under the given globs, relative to Rails.root.
  def ruby_files(*globs)
    globs.flat_map { |glob| Dir.glob(glob, base: Rails.root) }.select { |path| path.end_with?(".rb") }.sort.uniq
  end

  # Parses source (a file path relative to Rails.root, or a String with source:) and yields every node.
  def each_node(path, source: nil, &block)
    source ||= Rails.root.join(path).read
    result = Prism.parse(source)
    raise ArgumentError, "#{path} does not parse: #{result.errors.map(&:message).join(", ")}" if result.failure?

    walk(result.value, &block)
  end

  def walk(node, &block)
    yield node
    node.compact_child_nodes.each { |child| walk(child, &block) }
  end

  # The full constant name of a ConstantReadNode or ConstantPathNode ("Net::HTTP"), nil otherwise.
  def constant_name(node)
    return unless node.is_a?(Prism::ConstantReadNode) || node.is_a?(Prism::ConstantPathNode)

    node.full_name.delete_prefix("::")
  rescue Prism::ConstantPathNode::DynamicPartsInConstantPathError
    nil
  end

  # Whether name is the constant prefix or nested inside it ("Net::HTTP::Get" is under "Net::HTTP").
  def under?(name, prefix)
    name == prefix || name.start_with?("#{prefix}::")
  end

  def finding(path, node)
    Finding.new(path: path, line: node.location.start_line, snippet: node.slice.lines.first.strip)
  end
end
