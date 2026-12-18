#!/usr/bin/env python3
"""Setel / ganti password aplikasi Generator Kode Lisensi Sakuga.

Password TIDAK pernah disimpan polos — yang disimpan di keygen.html
hanya salt + hash PBKDF2-HMAC-SHA256 (600.000 iterasi, OWASP).
Bila ada yang menyalin file keygen.html, mereka tetap butuh password
untuk membukanya, dan hanya diberi 3x percobaan (lalu terkunci 15 menit).

Cara pakai:
  python3 set_password.py
  # → masukkan password baru (2x, tidak tampil di layar)
  # → keygen.html diperbarui (salt + hash baru)

  python3 set_password.py --show
  # → tampilkan salt + hash yang sedang tersimpan (untuk verifikasi)
"""

import getpass
import hashlib
import os
import re
import secrets
import sys

HTML = os.path.join(os.path.dirname(os.path.abspath(__file__)), "keygen.html")
ITERATIONS = 600_000
KEY_LEN = 32


def derive(password: str, salt_hex: str) -> str:
    salt = bytes.fromhex(salt_hex)
    dk = hashlib.pbkdf2_hmac("sha256", password.encode("utf-8"), salt, ITERATIONS, dklen=KEY_LEN)
    return dk.hex()


def read_html() -> str:
    with open(HTML, encoding="utf-8") as f:
        return f.read()


def write_html(text: str) -> None:
    with open(HTML, "w", encoding="utf-8") as f:
        f.write(text)


def set_password() -> int:
    pw1 = getpass.getpass("Password baru: ")
    if len(pw1) < 8:
        print("Password minimal 8 karakter.", file=sys.stderr)
        return 1
    pw2 = getpass.getpass("Ulangi password baru: ")
    if pw1 != pw2:
        print("Password tidak cocok.", file=sys.stderr)
        return 1
    salt_hex = secrets.token_hex(16)
    hash_hex = derive(pw1, salt_hex)
    html = read_html()
    html2, n1 = re.subn(r'(var PW_SALT = ")[0-9a-f]*(";)', r"\g<1>" + salt_hex + r"\g<2>", html)
    html2, n2 = re.subn(r'(var PW_HASH = ")[0-9a-f]*(";)', r"\g<1>" + hash_hex + r"\g<2>", html2)
    if n1 != 1 or n2 != 1:
        print("GAGAL: penanda PW_SALT/PW_HASH tidak ditemukan di keygen.html.", file=sys.stderr)
        return 1
    write_html(html2)
    print("Password generator diperbarui (PBKDF2-HMAC-SHA256, 600.000 iterasi).")
    print("Salt:", salt_hex)
    return 0


def show() -> int:
    html = read_html()
    m1 = re.search(r'var PW_SALT = "([0-9a-f]*)";', html)
    m2 = re.search(r'var PW_HASH = "([0-9a-f]*)";', html)
    print("Salt:", m1.group(1) if m1 else "(tidak ditemukan)")
    print("Hash:", m2.group(1) if m2 else "(tidak ditemukan)")
    print("Iterasi:", ITERATIONS)
    return 0


if __name__ == "__main__":
    if "--show" in sys.argv:
        raise SystemExit(show())
    raise SystemExit(set_password())
