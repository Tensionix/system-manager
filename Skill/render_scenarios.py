"""Render the Dev Manager scenario catalog into a Codex visualization fragment."""

import argparse
import base64
import html
import json
import subprocess
import tempfile
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]


def image_source(path):
    if path is None:
        return ""
    data = path.read_bytes()
    if not data.startswith(b"\x89PNG\r\n\x1a\n") or len(data) > 250_000:
        raise ValueError(f"Expected an app screenshot under 250 KB: {path}")
    return "data:image/png;base64," + base64.b64encode(data).decode("ascii")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--app", type=Path, default=ROOT / "App" / "AudionSystemManager.exe")
    parser.add_argument("--server-shot", type=Path)
    parser.add_argument("--install-shot", type=Path)
    parser.add_argument("--provider-shot", type=Path)
    args = parser.parse_args()

    app = args.app.resolve(strict=True)
    with tempfile.TemporaryDirectory(prefix="audion-scenarios-") as work:
        catalog = Path(work) / "catalog.json"
        subprocess.run(
            [str(app), "--basalt-server", "catalog", str(catalog)],
            cwd=ROOT, timeout=30, check=True,
        )
        data = json.loads(catalog.read_text(encoding="utf-8"))
    workspace = subprocess.run(
        [str(app), "--workspace", "catalog"], cwd=ROOT, timeout=15,
        check=True, stdout=subprocess.PIPE,
    )
    data["workspace"] = json.loads(workspace.stdout.decode("utf-8-sig"))
    def cli(*args):
        reply = subprocess.run([str(app), "--workspace", *args], cwd=ROOT, timeout=20,
                               check=True, stdout=subprocess.PIPE)
        return json.loads(reply.stdout.decode("utf-8-sig"))
    data["localAgent"] = cli("agent-catalog")
    data["kit"] = cli("kit-catalog")
    inventory = cli("agent-recommend")
    images = cli("agent-recommend", "vision")
    # Keep machine identifiers local. Resolve the chosen index again before planning.
    data["localAgent"]["ram"] = inventory["ramGiB"]
    data["localAgent"]["cards"] = [
        dict(name=item["device"]["name"], index=item["device"]["index"],
             total=item["device"]["total"], free=item["device"]["free"], basaltCompatible=item["device"]["basaltCompatible"],
             text=item["recommendation"], vision=match["recommendation"], tasks=item.get("tasks", []))
        for item in inventory["devices"] for match in images["devices"]
        if item["device"]["id"] == match["device"]["id"]
    ]
    providers = app.parent / "config" / "llm-providers.json"
    data["providers"] = json.loads(providers.read_text(encoding="utf-8"))
    data["root"] = str(ROOT)
    data["screenshots"] = {
        "server": image_source(args.server_shot),
        "install": image_source(args.install_shot),
        "providers": image_source(args.provider_shot),
    }

    fragment = ROOT / "Skill" / "scenarios.html"
    payload = json.dumps(data, ensure_ascii=False).replace("<", "\\u003c")
    rendered = fragment.read_text(encoding="utf-8").replace("__AUDION_CATALOG__", payload)
    rendered = rendered.replace("__DEFAULT_FOLDER__", html.escape(data["data"], quote=True))
    result = rendered.encode("utf-8")
    if len(result) > 1_000_000:
        raise ValueError("The visualization exceeds 1 MB.")
    args.out.write_bytes(result)
    print(args.out.resolve())


if __name__ == "__main__":
    main()
