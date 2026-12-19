import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from agent_sip import linux, notify


@unittest.skipUnless(sys.platform == "linux", "Linux file permissions")
class LinuxTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name) / "owner.json"
        env = patch.dict(os.environ, CREDENTIALS_DIRECTORY=folder.name, AGENT_CALL_TTS="offline")
        env.start()
        self.addCleanup(env.stop)
        self.image = "sha256:" + "a" * 64
        self.config = dict(caller="agent", owner="phone", password="fake123", image=self.image)

    def save(self):
        self.path.write_text(json.dumps(self.config))
        self.path.chmod(0o600)

    @patch.object(linux, "_credentials", side_effect=AssertionError)
    @patch.object(linux, "_image", return_value="local-id")
    @patch.object(linux, "_speech", return_value=b"clip")
    @patch("subprocess.run")
    def test_dry_run(self, run, *_):
        run.return_value = subprocess.CompletedProcess([], 0, b"PASS SIPp")
        self.assertEqual(notify("你好", True)["status"], "ready")
        self.assertEqual(run.call_args.args[0][-2:], ["local", "speech"])

    @patch.object(linux, "_image")
    @patch.object(linux, "_speech", side_effect=[b"body", b"prompt"])
    @patch("subprocess.run")
    def test_ring(self, run, speech, image):
        self.save()
        image.return_value = self.image
        run.return_value = subprocess.CompletedProcess([], 0, b"ACK_CONFIRMED\nAsterisk playback completed.")
        self.assertTrue(notify("你好", False)["acknowledged"])
        image.assert_called_once_with(self.image)
        run.assert_called_once()
        self.assertEqual(run.call_args.args[0][-3:], [self.image, "ring", "speech"])
        self.assertNotIn("fake123", str(run.call_args.args))
        self.assertEqual(run.call_args.kwargs["input"], b"agent\nphone\nfake123\nprompt\nbody\n")

    @patch("subprocess.run")
    def test_invalid_settings_never_dial(self, run):
        self.save()
        self.path.chmod(0o644)
        self.assertEqual(notify("test", False)["status"], "validation_failed")
        for field, value in (("owner", "agent"), ("owner", "abc\ndef"), ("image", "latest")):
            with patch.dict(self.config, {field: value}):
                self.save()
                self.assertEqual(notify("test", False)["status"], "validation_failed")
        run.assert_not_called()

    @patch.object(linux, "_output", side_effect=[b"wav", bytes(560002)])
    def test_too_long(self, _):
        with self.assertRaises(ValueError):
            linux._speech("test")
