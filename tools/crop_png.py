"""纯 Python 的 PNG 裁剪 / 放大工具（无第三方依赖，仅用于看截图细节）。

用法：
  python tools/crop_png.py <src.png> <dst.png> <x> <y> <w> <h> [--zoom N]

--zoom N 用最近邻把裁剪块放大 N 倍，方便肉眼判断是「模糊」还是「像素块」。
"""

import struct
import sys
import zlib


def read_png(path):
    with open(path, 'rb') as f:
        data = f.read()
    if data[:8] != b'\x89PNG\r\n\x1a\n':
        raise SystemExit('不是 PNG')

    pos = 8
    idat = bytearray()
    width = height = bit_depth = color_type = None
    while pos < len(data):
        length, ctype = struct.unpack('>I4s', data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if ctype == b'IHDR':
            width, height, bit_depth, color_type = struct.unpack('>IIBB', body[:10])
        elif ctype == b'IDAT':
            idat += body
        elif ctype == b'IEND':
            break

    if bit_depth != 8 or color_type not in (2, 6):
        raise SystemExit(f'只支持 8bit RGB/RGBA，实际 bit={bit_depth} type={color_type}')

    channels = 3 if color_type == 2 else 4
    raw = zlib.decompress(bytes(idat))
    stride = width * channels
    out = bytearray(stride * height)
    prev = bytearray(stride)
    p = 0
    for y in range(height):
        ftype = raw[p]
        p += 1
        line = bytearray(raw[p:p + stride])
        p += stride
        if ftype == 1:                       # Sub
            for i in range(channels, stride):
                line[i] = (line[i] + line[i - channels]) & 0xFF
        elif ftype == 2:                     # Up
            for i in range(stride):
                line[i] = (line[i] + prev[i]) & 0xFF
        elif ftype == 3:                     # Average
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                line[i] = (line[i] + ((left + prev[i]) >> 1)) & 0xFF
        elif ftype == 4:                     # Paeth
            for i in range(stride):
                a = line[i - channels] if i >= channels else 0
                b = prev[i]
                c = prev[i - channels] if i >= channels else 0
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                pr = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[i] = (line[i] + pr) & 0xFF
        elif ftype != 0:
            raise SystemExit(f'未知 filter {ftype}')
        out[y * stride:(y + 1) * stride] = line
        prev = line

    return width, height, channels, out


def write_png(path, width, height, channels, pixels):
    color_type = 2 if channels == 3 else 6
    stride = width * channels
    raw = bytearray()
    for y in range(height):
        raw.append(0)
        raw += pixels[y * stride:(y + 1) * stride]

    def chunk(tag, payload):
        return (struct.pack('>I', len(payload)) + tag + payload
                + struct.pack('>I', zlib.crc32(tag + payload) & 0xFFFFFFFF))

    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n')
        f.write(chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, color_type, 0, 0, 0)))
        f.write(chunk(b'IDAT', zlib.compress(bytes(raw), 6)))
        f.write(chunk(b'IEND', b''))


def main(argv):
    if len(argv) < 7:
        raise SystemExit(__doc__)
    src, dst = argv[1], argv[2]
    x, y, w, h = (int(v) for v in argv[3:7])
    zoom = 1
    if '--zoom' in argv:
        zoom = int(argv[argv.index('--zoom') + 1])

    width, height, channels, pixels = read_png(src)
    w = min(w, width - x)
    h = min(h, height - y)
    out = bytearray(w * zoom * h * zoom * channels)
    src_stride = width * channels
    dst_stride = w * zoom * channels
    for row in range(h):
        for col in range(w):
            base = (y + row) * src_stride + (x + col) * channels
            px = pixels[base:base + channels]
            for dy in range(zoom):
                start = (row * zoom + dy) * dst_stride + col * zoom * channels
                for dx in range(zoom):
                    out[start + dx * channels:start + (dx + 1) * channels] = px
    write_png(dst, w * zoom, h * zoom, channels, out)
    print(f'{src} [{x},{y} {w}x{h}] zoom x{zoom} -> {dst}')


if __name__ == '__main__':
    main(sys.argv)
