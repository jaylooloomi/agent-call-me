import os
import subprocess
import unittest
from unittest.mock import patch

from agent_sip import bridge, notify


class BridgeTests(unittest.TestCase):
    @patch("sys.platform", "win32")
    @patch.dict(os.environ, WINDIR="C:/Windows")
    @patch("subprocess.run")
    def test_windows_modes_and_no_retry(self, run):
        run.return_value = subprocess.CompletedProcess([], 0, b'{"status":"ready"}')
        self.assertEqual(notify("中文", True)["status"], "ready")
        self.assertEqual(run.call_args.args[0][-1], "DryRun")
        self.assertEqual(run.call_args.kwargs["input"], "中文".encode())
        run.reset_mock()
        run.return_value = subprocess.CompletedProcess([], 1, b"private")
        self.assertEqual(notify("test", False)["status"], "unknown")
        self.assertEqual(run.call_args.args[0][-1], "Call")
        run.assert_called_once()

    @patch("agent_sip.bridge.notify")
    def test_missing_profile_never_uses_linux_account(self, send):
        self.assertEqual(bridge.handle({"mode": "Call"})["stage"], "credentials")
        send.assert_not_called()

    @patch.dict(os.environ)
    @patch("agent_sip.bridge.notify")
    def test_forward_profile(self, send):
        profile = dict(caller="test", owner="phone", password="dummy")
        bridge.handle(dict(text="test", mode="Call", tts="offline", profile=profile))
        send.assert_called_once_with("test", False, profile=profile)
        self.assertEqual(os.environ["AGENT_CALL_TTS"], "offline")
