"""Run with: python3 -m unittest discover -s docs/examples -v"""

import base64
import unittest

from verify_webhook import verify_webhook


class VerificationTests(unittest.TestCase):
    # Independently generated binary vector, also checked against DelivR's HTTP sender.
    secret = "whsec_" + base64.b64encode(bytes(range(32))).decode()
    body = bytes([0, 255, 13, 10, 65])
    headers = {
        "webhook-id": "0193e49f-6200-7000-8000-000000000042",
        "webhook-timestamp": "1735689600",
        "webhook-signature": "v1,zk0wIxDDuua+RLZii8WFJ9KbR7UW7DYsb+fq6zeVlsE=",
    }

    def test_exact_binary_vector_and_case_insensitive_headers(self):
        headers = {key.upper(): value for key, value in self.headers.items()}
        self.assertEqual(
            self.headers["webhook-id"],
            verify_webhook(self.body, headers, [self.secret], now=1735689600),
        )

    def test_five_minute_boundary_in_both_directions(self):
        for offset in [-300, 300]:
            verify_webhook(self.body, self.headers, [self.secret], now=1735689600 + offset)
        for offset in [-301, 301]:
            with self.assertRaises(ValueError):
                verify_webhook(self.body, self.headers, [self.secret], now=1735689600 + offset)

    def test_each_signed_component_is_authenticated(self):
        for headers, body in [
            (self.headers, self.body + b" "),
            (self.headers | {"webhook-id": "another-delivery"}, self.body),
            (self.headers | {"webhook-timestamp": "1735689601"}, self.body),
        ]:
            with self.assertRaises(ValueError):
                verify_webhook(body, headers, [self.secret], now=1735689600)

    def test_rotation_accepts_any_trusted_key_and_ignores_unknown_versions(self):
        wrong_secret = "whsec_" + base64.b64encode(bytes([42] * 32)).decode()
        signatures = "v2,ignored v1,invalid " + self.headers["webhook-signature"]
        verify_webhook(
            self.body,
            self.headers | {"webhook-signature": signatures},
            [wrong_secret, self.secret],
            now=1735689600,
        )
        with self.assertRaises(ValueError):
            verify_webhook(self.body, self.headers, [wrong_secret], now=1735689600)

    def test_missing_or_invalid_metadata_and_signatures_are_rejected(self):
        for header in self.headers:
            with self.assertRaises(ValueError):
                verify_webhook(self.body, self.headers | {header: ""}, [self.secret], now=1735689600)
        with self.assertRaises(ValueError):
            verify_webhook(self.body, {}, [self.secret], now=1735689600)


if __name__ == "__main__":
    unittest.main()
