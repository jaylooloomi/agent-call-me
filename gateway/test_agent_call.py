import io
import json
import unittest
from contextlib import redirect_stdout
from unittest.mock import Mock, patch
from agent_call import main


class CliTests(unittest.TestCase):
    def invoke(self, *args, backend):
        out = io.StringIO()
        with redirect_stdout(out):
            code = main(["--backend", "fake", *args], {"fake": backend})
        return code, json.loads(out.getvalue())

    def test_replacement(self):
        fake = Mock(return_value={"status":"sent"})
        self.assertEqual(self.invoke("你好 & $()", backend=fake)[0], 0)
        fake.assert_called_once_with("你好 & $()", False)

    def test_invalid(self):
        fake = Mock()
        for value in ["  ", "x"*8193, "\0"]:
            self.assertEqual(self.invoke(value, backend=fake)[0], 2)
        fake.assert_not_called()

    def test_stdin(self):
        fake = Mock(return_value={"status":"ready"})
        with patch("sys.stdin", io.TextIOWrapper(io.BytesIO("中文".encode()))):
            self.assertEqual(self.invoke("--dry-run","-",backend=fake)[0], 0)
        fake.assert_called_once_with("中文", True)

    def test_uncertain_never_retries(self):
        fake = Mock(side_effect=TimeoutError("sensitive"))
        code, result = self.invoke("test",backend=fake)
        self.assertEqual(code, 1)
        self.assertFalse(result["retry"])
        fake.assert_called_once()
        self.assertNotIn("sensitive", str(result))

    def test_no_answer(self):
        fake = Mock(return_value={"status":"no_answer"})
        self.assertEqual(self.invoke("test",backend=fake)[0],1)
        fake.assert_called_once()
