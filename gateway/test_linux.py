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
        self.config = dict(caller="agent", owner="phone", password="fake123")

    def save(self):
        self.path.write_text(json.dumps(self.config))
        self.path.chmod(0o600)

    def test_valid_profile(self):
        self.save()
        self.assertEqual(linux._credentials(), b"agent\nphone\nfake123\n")

    @patch("subprocess.run")
    def test_invalid_settings_never_dial(self, run):
        self.save()
        self.path.chmod(0o644)
        self.assertEqual(notify("test", False)["status"], "validation_failed")
        for field, value in (("owner", "agent"), ("owner", "abc\ndef"), ("password", "")):
            with patch.dict(self.config, {field: value}):
                self.save()
                self.assertEqual(notify("test", False)["status"], "validation_failed")
        run.assert_not_called()

    @patch.object(linux, "_output", side_effect=[b"wav", bytes(560002)])
    def test_too_long(self, _):
        with self.assertRaises(ValueError):
            linux._speech("test")
