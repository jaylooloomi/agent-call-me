import os
import unittest
from unittest.mock import patch

from agent_sip import notify, speech


class SpeechTests(unittest.TestCase):
    @patch.dict(os.environ, AGENT_CALL_TTS="edge")
    @patch("agent_sip.speech._clip")
    def test_default(self, clip):
        self.assertEqual(speech.VOICE, "zh-TW-HsiaoChenNeural")
        clip.side_effect = [b"prompt", b"body"]
        self.assertEqual(speech.prepare("你好"), b"prompt\nbody\n")

    @patch("importlib.util.find_spec", return_value=True)
    @patch("sys.platform", "linux")
    @patch.dict(os.environ, AGENT_CALL_TTS="edge")
    @patch("agent_sip.speech._pair", side_effect=TimeoutError)
    @patch("subprocess.run")
    def test_failure_does_not_dial(self, run, *_):
        self.assertEqual(notify("test", True)["stage"], "tts")
        run.assert_not_called()

    @patch.dict(os.environ, AGENT_CALL_TTS="offline")
    @patch("agent_sip.speech._pair")
    def test_offline(self, pair):
        self.assertIsNone(speech.prepare("test"))
        pair.assert_not_called()
