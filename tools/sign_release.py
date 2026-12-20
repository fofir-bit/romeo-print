#!/usr/bin/env python3
"""Create update/latest.json for Romeo Print.
usage: sign_release.py <exe> <version> <download-url> <private-key.pem> [notes]"""
import sys, json, hashlib, base64
from cryptography.hazmat.primitives import serialization, hashes
from cryptography.hazmat.primitives.asymmetric import ec
exe, version, url, keyfile = sys.argv[1:5]
notes = sys.argv[5] if len(sys.argv) > 5 else ""
sha = hashlib.sha256(open(exe, "rb").read()).hexdigest()
key = serialization.load_pem_private_key(open(keyfile, "rb").read(), None)
sig = key.sign(f"{version}\n{sha}\n{url}".encode(), ec.ECDSA(hashes.SHA256()))
print(json.dumps({"version": version, "url": url, "sha256": sha, "notes": notes,
                  "signature": base64.b64encode(sig).decode()}, ensure_ascii=False, indent=2))
