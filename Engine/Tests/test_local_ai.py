"""Offline checks. No weights, GPU, Codex configuration or network access required."""
import contextlib
import io
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Source" / "LocalAI"))
import codex_local as local
import mcp_server as mcp


class LocalTests(unittest.TestCase):
    def test_inventory(self):
        cards = [{"index": 2}, {"index": 4}]
        self.assertIsNone(local.select_card(cards, None))
        self.assertEqual(local.select_card(cards, 4), cards[1])
        self.assertIsNone(local.select_card(cards, 0))

    def test_profiles(self):
        text = mcp.profiles(False)["enum"]
        vision = mcp.profiles(True)["enum"]
        self.assertEqual(len(text), 13)
        self.assertIn("glimmer-gsq-rco-iq2_xs",text)
        self.assertEqual({p+"-vision" for p in text if p.startswith("glimmer-")},{p for p in vision if p.startswith("glimmer-")})
        self.assertEqual({p for p in vision if not p.startswith("glimmer-")}, {"llama-vision", "gemma-vision", "inkling-vision", "qwen-vision", "llama-inkling-vision"})
        self.assertFalse(set(text).intersection(vision))

    def test_inkling_projector_and_winget(self):
        with patch.object(local.shutil, "which", return_value=str(Path.cwd()/"bin"/"llama-server.exe")):
            root = Path.cwd()/"empty-install"
            _, args, _ = local.setup(root, root/"models", "llama-inkling-vision", {"index": 0})
            self.assertEqual(Path(args[0]), Path.cwd()/"bin"/"llama-server.exe")
            self.assertEqual(Path(args[args.index("--mmproj")+1]).name, "mmproj-Inkling-2-Mini-BF16.gguf")
            self.assertNotIn("--model-draft", args)
            self.assertNotIn("--reasoning", args)
        _, args, _ = local.setup(root, root/"models", "inkling-vision", {"compute":"12.0"})
        self.assertEqual(args[args.index("--vision")+1],"dynamic")

    def test_request_boundaries(self):
        good = dict(host=local.HOST, prompt="test", profile="inkling")
        mcp.validate("audion_ask", good)
        for extra in [dict(gpu=True), dict(gpu=-1), dict(port=4000), dict(prompt="  "),
                      dict(host="wrong-"+local.HOST), dict(profile="llama-vision"), dict(manager="override")]:
            with self.assertRaises(ValueError):
                mcp.validate("audion_ask", good | extra)

    def test_component_views(self):
        for view, expected in [(None, ["component-list"]), ("inventory", ["component-list"]),
                               ("audit", ["component-audit"]), ("refresh", ["component-audit", "--refresh"])]:
            args = dict(host=local.HOST)
            if view:
                args["view"] = view
            mcp.validate("audion_components", args)
            server = mcp.Server(Path.cwd())
            server.active[1] = None
            with patch.object(mcp.sp, "run") as run, patch.object(server, "complete") as reply:
                run.return_value.returncode = 0
                run.return_value.stdout = b"[]"
                server.run(1, "audion_components", args)
                self.assertEqual(run.call_args.args[0][1:], ["--workspace", *expected, str(Path.cwd())])
                self.assertIn("components" if expected[0]=="component-list" else "audit", reply.call_args.args[1])
        for bad in [dict(host=local.HOST, view="apply"), dict(host="wrong-"+local.HOST, view="refresh")]:
            with self.assertRaises(ValueError):
                mcp.validate("audion_components", bad)

    def test_inbox(self):
        for name in ["../image.png", r"C:\image.png", r"\\server\image.png", "a.txt", "a.jpg:stream.png", "NUL.png"]:
            with self.assertRaises(ValueError):
                mcp.image_path(Path.cwd(), name)

    def test_stdio(self):
        server = mcp.Server(Path.cwd())
        def call(method,id=1,**params):
            data=dict(jsonrpc="2.0",method=method,params=params)
            if id is not None: data["id"]=id
            with contextlib.redirect_stdout(io.StringIO()) as out:
                server.dispatch(data)
                return json.loads(out.getvalue()) if id is not None else None
        self.assertIn("error", call("tools/list"))
        self.assertEqual(call("initialize",protocolVersion="2025-06-18")["result"]["protocolVersion"], "2025-06-18")
        call("notifications/initialized",None)
        self.assertEqual(len(call("tools/list")["result"]["tools"]), 5)
        # A benchmark with just host and profile is valid. Never launch one in this protocol test.
        mcp.validate("audion_benchmark", dict(host=local.HOST,profile="inkling"))
        self.assertEqual(call("tools/call",name="audion_benchmark",arguments={"host":local.HOST,"profile":"inkling","suite":"unknown"})["error"]["code"], -32602)
        self.assertEqual(call("tools/call",name="shell")["error"]["code"], -32602)
        self.assertEqual(call("ping")["result"], {})

    def test_staging_retry_only(self):
        def simulate(error, prompt):
            args = ["script", "ask", "--models", str(Path.cwd()), "--host", local.HOST, "--profile", "gemma"]
            with (patch.object(sys,"argv",args), patch.object(sys,"stdin",io.TextIOWrapper(io.BytesIO(prompt))),
                  patch.object(local,"guard_worker"), patch.object(local,"reserve",return_value=contextlib.nullcontext()),
                  patch.object(local,"inventory",return_value=[dict(index=1,compute="12.0")]),
                  patch.object(local,"execute",side_effect=[error,dict(answer="ok")]) as run):
                result = local.main()
                self.assertEqual(run.call_count, 2)
                self.assertEqual(run.call_args.args[0][0]["context"],16384)
                self.assertIn("fallback",result)
        simulate(local.StagingError(), b"hello")
        with self.assertRaises(local.StagingError): simulate(local.StagingError(), b"x"*6001)
        with self.assertRaises(TimeoutError): simulate(TimeoutError(), b"hello")


if __name__ == "__main__":
    unittest.main()
