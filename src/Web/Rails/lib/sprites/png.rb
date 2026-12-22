require "zlib"

module Sprites
  # Minimal PNG codec (stdlib only): writes and reads 8-bit RGBA images without interlacing.
  module Png
    SIGNATURE = "\x89PNG\r\n\x1a\n".b
    BIT_DEPTH = 8
    COLOR_TYPE_RGBA = 6
    BYTES_PER_PIXEL = 4

    Image = Data.define(:width, :height, :pixels) do
      # Pixels are rows of [r, g, b, a] arrays.
      def pixel(x, y) = pixels.fetch(y).fetch(x)
    end

    module_function

    # pixels: rows of [r, g, b, a]. Every row uses filter type 0, so the output depends only on the pixels
    # and the zlib implementation.
    def encode(pixels)
      height = pixels.size
      width = pixels.first.size
      raise ArgumentError, "rows differ in width" unless pixels.all? { |row| row.size == width }

      raw = pixels.map { |row| "\x00".b + row.flatten.pack("C*") }.join
      header = [ width, height, BIT_DEPTH, COLOR_TYPE_RGBA, 0, 0, 0 ].pack("NNCCCCC")
      SIGNATURE + chunk("IHDR", header) + chunk("IDAT", Zlib::Deflate.deflate(raw, Zlib::BEST_COMPRESSION)) + chunk("IEND", "")
    end

    # Width and height from the IHDR chunk, without decoding the image data.
    def dimensions(bytes)
      check_signature(bytes)
      raise ArgumentError, "first chunk is not IHDR" unless bytes.byteslice(12, 4) == "IHDR"

      bytes.byteslice(16, 8).unpack("NN")
    end

    def decode(bytes)
      check_signature(bytes)
      header, data = read_chunks(bytes)
      width, height, depth, color_type, _compression, _filter, interlace = header.unpack("NNCCCCC")
      unless depth == BIT_DEPTH && color_type == COLOR_TYPE_RGBA && interlace.zero?
        raise ArgumentError, "only 8-bit RGBA PNGs without interlacing are supported"
      end

      Image.new(width:, height:, pixels: unfilter(Zlib::Inflate.inflate(data), width, height))
    end

    def chunk(type, data)
      [ data.bytesize ].pack("N") + type.b + data.b + [ Zlib.crc32(type + data) ].pack("N")
    end

    def check_signature(bytes)
      raise ArgumentError, "not a PNG file" unless bytes.byteslice(0, 8) == SIGNATURE
    end

    def read_chunks(bytes)
      offset = SIGNATURE.bytesize
      header = nil
      data = +"".b
      while offset < bytes.bytesize
        length, type = bytes.byteslice(offset, 8).unpack("Na4")
        body = bytes.byteslice(offset + 8, length)
        raise ArgumentError, "CRC mismatch in #{type}" unless Zlib.crc32(type + body) == bytes.byteslice(offset + 8 + length, 4).unpack1("N")

        header = body if type == "IHDR"
        data << body if type == "IDAT"
        offset += length + 12
      end
      [ header || raise(ArgumentError, "no IHDR chunk"), data ]
    end

    # Reverses the five PNG filter types row by row.
    def unfilter(raw, width, height)
      stride = width * BYTES_PER_PIXEL
      previous = Array.new(stride, 0)
      Array.new(height) do |y|
        line = raw.byteslice(y * (stride + 1), stride + 1).bytes
        filter = line.shift
        row = []
        line.each_with_index do |byte, i|
          left = i >= BYTES_PER_PIXEL ? row[i - BYTES_PER_PIXEL] : 0
          up = previous[i]
          up_left = i >= BYTES_PER_PIXEL ? previous[i - BYTES_PER_PIXEL] : 0
          row << ((byte + predictor(filter, left, up, up_left)) & 0xff)
        end
        previous = row
        row.each_slice(BYTES_PER_PIXEL).to_a
      end
    end

    def predictor(filter, left, up, up_left)
      case filter
      when 0 then 0
      when 1 then left
      when 2 then up
      when 3 then (left + up) / 2
      when 4 then paeth(left, up, up_left)
      else raise ArgumentError, "unknown PNG filter type #{filter}"
      end
    end

    def paeth(left, up, up_left)
      estimate = left + up - up_left
      distances = [ (estimate - left).abs, (estimate - up).abs, (estimate - up_left).abs ]
      return left if distances[0] <= distances[1] && distances[0] <= distances[2]

      distances[1] <= distances[2] ? up : up_left
    end
  end
end
