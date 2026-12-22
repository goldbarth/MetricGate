# Status label that never relies on color alone (#262; plan "Accessibility"): every status renders a
# pixel icon and a text label; the tone color is a third, redundant cue.
#
# The icons are inline SVG pixel grids with shape-rendering="crispEdges" (plan "Assets") that take the
# text color, so no raw color appears here. They are decorative; the label carries the meaning.
class StatusBadgeComponent < ViewComponent::Base
  # status => [default label, icon]
  STATUSES = {
    allow: [ "Allowed", :check ],
    deny: [ "Denied", :cross ],
    warn: [ "Warning", :exclamation ],
    info: [ "Info", :info ]
  }.freeze

  # 7×7 pixel icons, "#" is a filled pixel.
  ICONS = {
    check: %w[
      .......
      ......#
      .....##
      #...##.
      ##.##..
      .###...
      ..#....
    ],
    cross: %w[
      #.....#
      ##...##
      .##.##.
      ..###..
      .##.##.
      ##...##
      #.....#
    ],
    exclamation: %w[
      ..###..
      ..###..
      ..###..
      ..###..
      .......
      ..###..
      ..###..
    ],
    info: %w[
      ..###..
      .......
      .####..
      ..###..
      ..###..
      ..###..
      .#####.
    ]
  }.freeze

  ICON_SIZE = 7

  def self.icon_path(icon)
    ICONS.fetch(icon).each_with_index.flat_map do |row, y|
      row.each_char.each_with_index.filter_map { |pixel, x| "M#{x} #{y}h1v1h-1z" if pixel == "#" }
    end.join
  end

  def initialize(status:, label: nil)
    @status = status.to_sym
    raise ArgumentError, "unknown status #{status.inspect}" unless STATUSES.key?(@status)

    default_label, @icon = STATUSES.fetch(@status)
    @label = label.presence || default_label
  end

  def call
    tag.span(class: [ "status-badge", "status-badge-#{@status}" ], data: { status: @status }) do
      safe_join([ icon, tag.span(@label, class: "status-badge-label") ])
    end
  end

  private

  def icon
    tag.svg(class: "status-badge-icon", viewBox: "0 0 #{ICON_SIZE} #{ICON_SIZE}", width: ICON_SIZE * 2, height: ICON_SIZE * 2,
      fill: "currentColor", "shape-rendering": "crispEdges", focusable: "false",
      aria: { hidden: "true" }, data: { icon: @icon }) do
      tag.path(d: self.class.icon_path(@icon))
    end
  end
end
