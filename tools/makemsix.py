#!/usr/bin/env python3
"""Monta um .msix simples (sem compressão) a partir de uma pasta, no formato que o
Windows espera: arquivos + AppxBlockMap.xml + [Content_Types].xml, com zip64 no final.
Depois é só assinar com o osslsigncode.

Uso: makemsix.py <pasta> <saida.msix>
"""
import base64
import hashlib
import os
import struct
import sys
import zlib

BLOCK = 64 * 1024
DOS_TIME, DOS_DATE = 0, (2026 - 1980) << 9 | 1 << 5 | 1


def collect(root):
    files = []
    for dp, _, names in os.walk(root):
        for n in sorted(names):
            full = os.path.join(dp, n)
            rel = os.path.relpath(full, root).replace(os.sep, "/")
            files.append((rel, open(full, "rb").read()))
    # o manifesto vai por último entre os arquivos do pacote (igual ao MakeAppx)
    files.sort(key=lambda f: (f[0] == "AppxManifest.xml", f[0].lower()))
    return files


def local_header(name, data, stored, method):
    n = name.encode("utf-8")
    crc = zlib.crc32(data) & 0xFFFFFFFF
    hdr = struct.pack("<IHHHHHIIIHH", 0x04034B50, 45, 0, method, DOS_TIME, DOS_DATE, crc, len(stored), len(data), len(n), 0) + n
    return hdr, crc


def central_entry(name, data, stored, method, crc, offset):
    n = name.encode("utf-8")
    return struct.pack("<IHHHHHHIIIHHHHHII", 0x02014B50, 45, 45, 0, method, DOS_TIME, DOS_DATE, crc,
                       len(stored), len(data), len(n), 0, 0, 0, 0, 0, offset) + n


def deflate(data):
    c = zlib.compressobj(9, zlib.DEFLATED, -15)
    return c.compress(data) + c.flush()


def blockmap(entries):
    out = ['<?xml version="1.0" encoding="UTF-8" standalone="no"?>',
           '<BlockMap xmlns="http://schemas.microsoft.com/appx/2010/blockmap" HashMethod="http://www.w3.org/2001/04/xmlenc#sha256">']
    for name, data, lfh in entries:
        winname = name.replace("/", "\\")
        out.append(f'<File Name="{winname}" Size="{len(data)}" LfhSize="{lfh}">')
        for i in range(0, max(len(data), 1), BLOCK):
            chunk = data[i:i + BLOCK]
            if not chunk and i > 0:
                break
            h = base64.b64encode(hashlib.sha256(chunk).digest()).decode()
            out.append(f'<Block Hash="{h}"/>')
        out.append('</File>')
    out.append('</BlockMap>')
    return "\r\n".join(out).encode("utf-8")


def content_types(names):
    exts = sorted({os.path.splitext(n)[1][1:].lower() for n in names if n != "AppxManifest.xml"} - {""})
    types = {"png": "image/png", "dll": "application/x-msdownload", "exe": "application/x-msdownload", "xml": "application/xml"}
    parts = ['<?xml version="1.0" encoding="UTF-8"?>',
             '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">']
    for e in exts:
        parts.append(f'<Default Extension="{e}" ContentType="{types.get(e, "application/octet-stream")}"/>')
    parts.append('<Override PartName="/AppxManifest.xml" ContentType="application/vnd.ms-appx.manifest+xml"/>')
    parts.append('<Override PartName="/AppxBlockMap.xml" ContentType="application/vnd.ms-appx.blockmap+xml"/>')
    parts.append('</Types>')
    return "".join(parts).encode("utf-8")


def main(src, dst):
    files = collect(src)
    body = bytearray()
    central = bytearray()
    entries = []
    names = []

    def add(name, data, comprimir=False):
        # o [Content_Types].xml vai comprimido: o osslsigncode o reescreve (para pôr o AppxSignature.p7x) sempre
        # comprimido, mas mantinha o método "sem compressão" de um original guardado assim, e o Windows recusava o
        # pacote como corrompido (0x80073CF0 / 0x80070570) — era o "Adicionar nota" fora do menu novo do Windows 11
        method = 8 if comprimir else 0
        stored = deflate(data) if comprimir else data
        hdr, crc = local_header(name, data, stored, method)
        offset = len(body)
        body.extend(hdr)
        body.extend(stored)
        central.extend(central_entry(name, data, stored, method, crc, offset))
        names.append(name)
        return len(hdr)

    for name, data in files:
        lfh = add(name, data)
        entries.append((name, data, lfh))
    add("AppxBlockMap.xml", blockmap(entries))
    add("[Content_Types].xml", content_types([n for n, _ in files]), comprimir=True)

    cd_offset = len(body)
    count = len(names)
    out = bytes(body) + bytes(central)
    zip64_eocd_offset = len(out)
    # zip64 end of central directory record
    out += struct.pack("<IQHHIIQQQQ", 0x06064B50, 44, 45, 45, 0, 0, count, count, len(central), cd_offset)
    # zip64 locator
    out += struct.pack("<IIQI", 0x07064B50, 0, zip64_eocd_offset, 1)
    # end of central directory (valores no zip64)
    out += struct.pack("<IHHHHIIH", 0x06054B50, 0, 0, 0xFFFF, 0xFFFF, 0xFFFFFFFF, 0xFFFFFFFF, 0)
    with open(dst, "wb") as f:
        f.write(out)
    print(f"{dst}: {count} entradas, {len(out)} bytes")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
