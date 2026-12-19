import subprocess
import unittest
from unittest.mock import patch

from agent_sip import linux, native


class NativeTests(unittest.TestCase):
    def test_no_docker_binding(self):
        cfg = dict(caller="test", owner="phone", password="dummy")
        self.assertIsNone(linux._validate(cfg, native=True)[0])
        with self.assertRaises(KeyError):
            linux._validate(cfg)
        with self.assertRaises(ValueError):
            linux._validate(dict(cfg, owner="other@domain"), native=True)

    @unittest.skipUnless(native.sys.platform == "linux", "Linux only")
    @patch("importlib.util.find_spec", return_value=True)
    @patch.object(native.speech, "prepare", return_value=b"YWI=\nY2Q=\n")
    @patch.object(linux, "_credentials")
    @patch("subprocess.run")
    def test_isolation(self, run, credentials, *_):
        run.return_value = subprocess.CompletedProcess([], 0, b'RESULT {"status":"ready"}')
        self.assertEqual(native.notify("test", True)["status"], "ready")
        credentials.assert_not_called()
        self.assertEqual(run.call_args.args[0][-1], "local")
        self.assertEqual(run.call_args.kwargs["input"], b"")
        run.reset_mock()
        credentials.return_value = None, b"caller\nowner\ndummy\n"
        run.return_value = subprocess.CompletedProcess([], 1, b"")
        self.assertEqual(native.notify("test", False), {"status": "unknown", "retry": False})
        run.assert_called_once()
        self.assertNotIn("dummy", str(run.call_args.args))
        self.assertEqual(run.call_args.args[0][-1], "ring")
