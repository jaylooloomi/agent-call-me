import subprocess
import unittest
from unittest.mock import patch
import agent_sip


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
        run.return_value = subprocess.CompletedProcess([], 0, b"Asterisk playback completed.")
        result = agent_sip.notify("test", False)
        self.assertEqual(result["status"], "sent")
        self.assertFalse(result["audible_confirmed"])
