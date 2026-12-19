import os
import subprocess
import unittest
from unittest.mock import patch

from agent_sip import notify, speech


class SpeechTests(unittest.TestCase):
    @patch.dict(os.environ, {"WINDIR": "C:/Windows"}, clear=True)
    @patch("sys.platform", "win32")
    @patch("subprocess.run")
    @patch("agent_sip.speech._clip")
    def test_default(self, clip, run):
        self.assertEqual(speech.VOICE, "zh-TW-HsiaoChenNeural")
        clip.side_effect = [b"prompt", b"body"]
        run.return_value = subprocess.CompletedProcess([], 0, b"PASS SIPp")
        self.assertEqual(notify("你好", True)["status"], "ready")
        self.assertEqual(run.call_args.kwargs["input"], b"prompt\nbody\n")
        self.assertIn("-Prepared", run.call_args.args[0])
        self.assertNotIn("-Call", run.call_args.args[0])

    @patch.dict(os.environ, AGENT_CALL_TTS="edge")
    @patch("agent_sip.speech._pair", side_effect=TimeoutError)
    @patch("subprocess.run")
    def test_failure_does_not_dial(self, run, _):
        self.assertEqual(notify("test", False)["stage"], "tts")
        run.assert_not_called()

    @patch.dict(os.environ, AGENT_CALL_TTS="offline")
    @patch("agent_sip.speech._pair")
    def test_offline(self, pair):
        self.assertIsNone(speech.prepare("test"))
        pair.assert_not_called()
