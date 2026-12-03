"""Standard Webhooks v1 receiver example (Python standard library only)."""

import base64
import binascii
import hashlib
import hmac
import time
from collections.abc import Mapping, Sequence


def verify_webhook(
    body: bytes,
    headers: Mapping[str, str],
    signing_secrets: Sequence[str],
    *,
    now: int | None = None,
) -> str:
    """Return the authenticated Delivery ID, or raise ValueError. Do not parse body first."""
    headers = {name.lower(): value for name, value in headers.items()}
    try:
        identifier = headers["webhook-id"]
        timestamp = headers["webhook-timestamp"]
        signatures = headers["webhook-signature"]
        if not identifier or not timestamp.isascii() or not timestamp.isdecimal():
            raise ValueError
        current = int(time.time()) if now is None else now
        if abs(current - int(timestamp)) > 300:
            raise ValueError
    except (KeyError, ValueError):
        raise ValueError("Invalid webhook metadata or timestamp") from None

    candidates = []
    for token in signatures.split():
        version, separator, encoded = token.partition(",")
        if version != "v1" or not separator:
            continue
        try:
            candidates.append(base64.b64decode(encoded, validate=True))
        except (binascii.Error, ValueError):
            continue

    signed = f"{identifier}.{timestamp}.".encode("utf-8") + body
    for secret in signing_secrets:
        if not secret.startswith("whsec_"):
            raise ValueError("Invalid signing-secret configuration")
        key = base64.b64decode(secret[6:], validate=True)
        expected = hmac.digest(key, signed, hashlib.sha256)
        if any(hmac.compare_digest(expected, candidate) for candidate in candidates):
            return identifier
    raise ValueError("Invalid webhook signature")
