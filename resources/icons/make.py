#!/usr/bin/env python3
"""Pack the icons of the program and of its monitor.

The chip is Maskrom Studio's (its resources/icons), with a wrench on it, or a pulse.
Below 40 pixels the pins and the grey tile go, so that it stays clear.

    python3 resources/icons/make.py <name> <folder with N.png>    pack <name>.ico

The PNGs are the SVGs drawn at 16, 20, 24, 32, 40, 48, 64, 128 and 256
pixels, up to 32 from the small one. The .ico files are committed;
rockchip-monitor.ico is woa-rockchip's tools/rk-monitor/rk-monitor.ico.
"""
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)


def pack(name, folder):
    data = [open(os.path.join(folder, "%d.png" % s), "rb").read() for s in SIZES]
    out = struct.pack("<HHH", 0, 1, len(SIZES))
    at = 6 + 16 * len(SIZES)
    for s, d in zip(SIZES, data):
        out += struct.pack("<BBBBHHII", s % 256, s % 256, 0, 0, 1, 32, len(d), at)
        at += len(d)
    open(os.path.join(HERE, name + ".ico"), "wb").write(out + b"".join(data))


if __name__ == "__main__":
    pack(sys.argv[1], sys.argv[2])
