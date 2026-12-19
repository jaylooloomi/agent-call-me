import subprocess
import unittest
from unittest.mock import patch
import agent_sip


@patch("agent_sip.sys.platform", "win32")
@patch.dict("os.environ", {"WINDIR": "C:/Windows", "AGENT_CALL_TTS": "offline"})
class SipTests(unittest.TestCase):
    @patch("agent_sip.subprocess.run")
    def test_local_only(self, run):
        run.return_value = subprocess.CompletedProcess([], 0, b"PASS SIPp")
        self.assertEqual(agent_sip.notify("test", True)["status"], "ready")
        self.assertNotIn("-Call", run.call_args.args[0])

    @patch("agent_sip.subprocess.run")
    def test_no_redial(self, run):
        run.return_value = subprocess.CompletedProcess([], 0, b"SIP answered")
        self.assertEqual(agent_sip.notify("test", False)["status"], "unknown")
        run.assert_called_once()
        self.assertIn("-Call", run.call_args.args[0])

    @patch("agent_sip.subprocess.run")
    def test_playback(self, run):
        run.return_value = subprocess.CompletedProcess([], 0, b"ACK_UNCONFIRMED\nAsterisk playback completed.")
        result = agent_sip.notify("test", False)
        self.assertEqual(result["status"], "sent")
        self.assertFalse(result["audible_confirmed"])
        self.assertFalse(result["acknowledged"])

    @patch("agent_sip.subprocess.run")
    def test_ack(self, run):
        run.return_value = subprocess.CompletedProcess([], 0, b"ACK_CONFIRMED\nAsterisk playback completed.")
        self.assertTrue(agent_sip.notify("test", False)["acknowledged"])

    @patch("agent_sip.subprocess.run")
    def test_no_playback(self, run):
        run.return_value = subprocess.CompletedProcess([], 1, b"ACK_CONFIRMED")
        self.assertEqual(agent_sip.notify("test", False)["status"], "unknown")

    def test_default(self):
        import agent_call
        with patch.dict("os.environ", {}, clear=True):
            self.assertEqual(agent_call.main(["hello"], {"sip": lambda *_: {"status": "sent"}}), 0)
