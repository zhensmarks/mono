#!/usr/bin/env python3
"""Generator kode lisensi Sakuga (offline, untuk abeng saja).

JANGAN dibagikan ke pembeli dan JANGAN dimasukkan ke binary app —
tool ini yang MEMBUAT kode; app hanya MEMVALIDASI.

Cara pakai:
  # Kode pembeli (machine-bound) — butuh ID komputer pembeli:
  python3 gen_license.py --machine-id "AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE"
  # → SAKUGA-XXXX-XXXX-XXXX

  # Kode admin abeng (buka di komputer mana saja):
  python3 gen_license.py --admin
  # → SAKUGA-ADMIN-XXXX-XXXX

Secret: dibaca dari env BMACHINE_LICENSE_SECRET; bila tidak diset,
dipakai PLACEHOLDER yang sama dengan `src/license.rs`
(DEFAULT_LICENSE_SECRET). PENTING: ganti secret SEBELUM rilis
(build app dengan env yang sama) — mengganti secret membatalkan
SEMUA kode yang sudah diterbitkan.

Algoritma (harus SAMA PERSIS dengan src/license.rs):
  - Crockford base32 (alfabet 0123456789ABCDEFGHJKMNPQRSTVWXYZ).
  - Kode pembeli = sidik jari mesin (4 char = 20 bit pertama
    SHA256(machine_id ternormalisasi)) + tag (8 char = 40 bit
    pertama HMAC-SHA256(secret, "sakuga-license-v1:"+machine_id)).
  - Kode admin = tag (8 char = 40 bit pertama HMAC-SHA256(secret,
    "sakuga-license-admin-v1")) — tanpa machine ID.
  - Normalisasi machine ID: huruf kecil, buang semua karakter
    non-alfanumerik (strip/spasi tidak berpengaruh).
"""

import argparse
import hashlib
import hmac
import os
import sys

DEFAULT_SECRET = "P0Aj7Dn3f2pYGMXOFzNEuNyzqhz8Qa3kaDz4jvBavxnfZ4Zw"
CROCKFORD = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"


def secret() -> str:
    return os.environ.get("BMACHINE_LICENSE_SECRET") or DEFAULT_SECRET


def normalize_machine_id(raw: str) -> str:
    return "".join(c.lower() for c in raw if c.isalnum())


def crockford_bits(data: bytes, nbits: int) -> str:
    assert nbits % 5 == 0
    out = []
    acc = 0
    acc_bits = 0
    for b in data:
        acc = (acc << 8) | b
        acc_bits += 8
        while acc_bits >= 5 and len(out) < nbits // 5:
            shift = acc_bits - 5
            out.append(CROCKFORD[(acc >> shift) & 0x1F])
            acc_bits -= 5
            acc &= (1 << acc_bits) - 1
    return "".join(out)


def buyer_code(machine_id: str, sec: str) -> str:
    mid = normalize_machine_id(machine_id)
    if not mid:
        raise ValueError("machine-id kosong")
    fp = crockford_bits(hashlib.sha256(mid.encode()).digest(), 20)
    tag = hmac.new(
        sec.encode(), f"sakuga-license-v1:{mid}".encode(), hashlib.sha256
    ).digest()
    return f"SAKUGA-{fp}-{crockford_bits(tag, 40)[:4]}-{crockford_bits(tag, 40)[4:]}"


def admin_code(sec: str) -> str:
    tag = hmac.new(
        sec.encode(), b"sakuga-license-admin-v1", hashlib.sha256
    ).digest()
    t = crockford_bits(tag, 40)
    return f"SAKUGA-ADMIN-{t[:4]}-{t[4:]}"


def main() -> int:
    p = argparse.ArgumentParser(description="Generator kode lisensi Sakuga")
    p.add_argument("--machine-id", default="",
                   help="ID komputer pembeli (MachineGuid / machine-id)")
    p.add_argument("--admin", action="store_true",
                   help="buat kode ADMIN (buka di komputer mana saja)")
    args = p.parse_args()
    sec = secret()
    # Peringatan hanya bila secret masih PLACEHOLDER lama (2 Des 2026:
    # DEFAULT_SECRET kini secret ASLI — cek pakai literal placeholder,
    # bukan DEFAULT_SECRET, supaya tidak false alarm).
    if sec == "BMACHINE-LICENSE-PLACEHOLDER-REPLACE-BEFORE-RELEASE":
        print("PERINGATAN: memakai secret PLACEHOLDER — ganti sebelum rilis!",
              file=sys.stderr)
    if args.admin:
        print(admin_code(sec))
        return 0
    if not args.machine_id:
        p.error("--machine-id wajib diisi (atau pakai --admin)")
    print(buyer_code(args.machine_id, sec))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
