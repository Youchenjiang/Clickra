"""Guarded process execution must fail before launching unsafe commands."""
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import process_guard


class ProcessGuardTests(unittest.TestCase):
    def test_rejects_mutations_unknown_tools_and_control_bytes(self):
        for args in (["gh", "pr", "merge", "178"], ["git", "push", "origin"],
                     ["git", "remote", "add", "evil", "https://evil.invalid"],
                     ["git", "branch", "-D", "main"],
                     ["git", "reset", "--hard", "HEAD"],
                     ["git", "log", "--exec=evil"],
                     ["python", "-c", "print(1)"], ["gh", "api", "repos/a/b/pulls/1"],
                     ["gh", "pr", "view", "178\n--web"], ["git", "log", "bad\x00argument"]):
            with self.subTest(args=args), patch.object(process_guard.subprocess, "run") as call:
                with self.assertRaises(ValueError):
                    process_guard.invoke(args)
                call.assert_not_called()

    def test_git_allowlist_accepts_only_exact_read_operations(self):
        fake = Path(__file__).resolve()
        with patch.object(process_guard.shutil, "which", return_value=str(fake)), \
             patch.object(process_guard.subprocess, "run") as run:
            for args in process_guard.GIT_READ_OPERATIONS:
                with self.subTest(args=args):
                    process_guard.invoke(["git", *args])
            self.assertEqual(len(process_guard.GIT_READ_OPERATIONS), run.call_count)

    def test_diff_target_pattern_accepts_sha_and_rejects_arbitrary_ref(self):
        fake = Path(__file__).resolve()
        sha = "a" * 40
        with patch.object(process_guard.shutil, "which", return_value=str(fake)), \
             patch.object(process_guard.subprocess, "run") as run:
            process_guard.invoke(["git", "diff", "-z", "--name-only", "--no-renames", f"origin/main...{sha}"])
            self.assertEqual(1, run.call_count)

        for bad in ("main", "HEAD~1", "origin/main...main;rm", f"origin/main...{sha};evil"):
            with self.subTest(bad=bad), patch.object(process_guard.subprocess, "run") as call:
                with self.assertRaises(ValueError):
                    process_guard.invoke(["git", "diff", "-z", "--name-only", "--no-renames", bad])
                call.assert_not_called()

    def test_allowed_gh_uses_absolute_binary_and_no_shell(self):
        fake = Path(__file__).resolve()
        with patch.object(process_guard.shutil, "which", return_value=str(fake)), \
             patch.object(process_guard.subprocess, "run") as run:
            process_guard.invoke(["gh", "pr", "checks", "178"])
            self.assertEqual(str(fake), run.call_args.args[0][0])
            self.assertIs(False, run.call_args.kwargs["shell"])
            self.assertIs(False, run.call_args.kwargs["check"])

    def test_output_is_read_as_utf8_whatever_the_system_code_page(self):
        fake = Path(__file__).resolve()
        with patch.object(process_guard.shutil, "which", return_value=str(fake)), \
             patch.object(process_guard.subprocess, "run") as run:
            process_guard.invoke(["gh", "release", "view", "v4.2.2.0", "--json", "body,assets"])
            self.assertEqual("utf-8", run.call_args.kwargs["encoding"])

    def test_strips_antigravity_loopback_proxy_and_temp_ca(self):
        import os
        import tempfile
        cert_path = os.path.join(tempfile.gettempdir(), "proxy_cert_1234.pem")
        for marker in (
            {"ANTIGRAVITY_LS_VERSION": "1.2.3"},
            {"TEMP": tempfile.gettempdir(), "GIT_SSL_CAINFO": cert_path},
        ):
            base = {
                "PATH": "/usr/bin",
                "HTTP_PROXY": "http://127.0.0.1:60844",
                "https_proxy": "http://localhost:60844",
                "ALL_PROXY": "socks5://127.0.0.1:60844",
                "GIT_SSL_CAINFO": cert_path,
                "SSL_CERT_FILE": cert_path,
                **marker,
            }
            process_guard.PROXY_STATE["noticed"] = False
            cleaned = process_guard.direct_network_env(base)
            for key in (
                "HTTP_PROXY", "https_proxy", "ALL_PROXY",
                "GIT_SSL_CAINFO", "SSL_CERT_FILE",
            ):
                self.assertNotIn(key, cleaned)
            self.assertEqual("/usr/bin", cleaned["PATH"])

    def test_keeps_non_loopback_proxy(self):
        base = {
            "HTTP_PROXY": "http://proxy.corp.local:8080",
            "HTTPS_PROXY": "http://proxy.corp.local:8080",
            "ANTIGRAVITY_LS_VERSION": "1.2.3",
            "SSL_CERT_FILE": "/etc/ssl/cert.pem",
        }
        cleaned = process_guard.direct_network_env(base)
        self.assertEqual(base, cleaned)

    def test_keeps_loopback_proxy_without_antigravity_signature(self):
        base = {
            "HTTP_PROXY": "http://127.0.0.1:8888",
            "HTTPS_PROXY": "http://127.0.0.1:8888",
            "SSL_CERT_FILE": "/etc/ssl/custom.pem",
        }
        cleaned = process_guard.direct_network_env(base)
        self.assertEqual(base, cleaned)

    def test_keeps_proxy_when_clickra_keep_proxy_set(self):
        base = {
            "HTTP_PROXY": "http://127.0.0.1:60844",
            "HTTPS_PROXY": "http://127.0.0.1:60844",
            "ANTIGRAVITY_LS_VERSION": "1.2.3",
            "GIT_SSL_CAINFO": "C:/Temp/proxy_cert_abc.pem",
            "CLICKRA_KEEP_PROXY": "1",
        }
        cleaned = process_guard.direct_network_env(base)
        self.assertEqual(base, cleaned)

    def test_mixed_environment_preserves_corporate_proxy_and_ca(self):
        import os
        import tempfile
        cert_path = os.path.join(tempfile.gettempdir(), "proxy_cert_9999.pem")
        base = {
            "TEMP": tempfile.gettempdir(),
            "HTTP_PROXY": "http://127.0.0.1:60844",
            "HTTPS_PROXY": "http://proxy.corp.local:8443",
            "GIT_SSL_CAINFO": cert_path,
            "SSL_CERT_FILE": "/etc/ssl/corporate-ca.pem",
            "ANTIGRAVITY_LS_VERSION": "1.2.3",
        }
        process_guard.PROXY_STATE["noticed"] = False
        cleaned = process_guard.direct_network_env(base)
        self.assertNotIn("HTTP_PROXY", cleaned)
        self.assertNotIn("GIT_SSL_CAINFO", cleaned)
        self.assertEqual("http://proxy.corp.local:8443", cleaned["HTTPS_PROXY"])
        self.assertEqual("/etc/ssl/corporate-ca.pem", cleaned["SSL_CERT_FILE"])


if __name__ == "__main__":
    unittest.main()
