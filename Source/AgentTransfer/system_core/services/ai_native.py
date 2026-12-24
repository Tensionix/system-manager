from __future__ import annotations

import json
import os
import queue
import re
import shutil
import subprocess
import threading
import time
from pathlib import Path
from typing import Any

from system_core.core.jobs import hidden_subprocess_kwargs


CODEX_VERSIONS = {"0.163.0", "0.177.4"}
GROK_VERSIONS = {"1.0.62", "1.0.77"}


def executable(name: str) -> str:
    found = shutil.which(name)
    if not found:
        raise RuntimeError(f"{name} is required to verify restored sessions")
    return found


def native_version(name: str) -> str:
    result = subprocess.run([executable(name), "--version"], capture_output=True, timeout=10, **hidden_subprocess_kwargs())
    if result.returncode:
        raise RuntimeError(f"Cannot determine {name} version")
    parts = result.stdout.decode("utf-8", errors="replace").strip().split()
    if len(parts) < 2:
        raise RuntimeError(f"Unknown {name} version")
    return parts[1]


def require_version(app: str, allow_newer: bool = False) -> str:
    version = native_version(app)
    supported = CODEX_VERSIONS if app == "codex" else GROK_VERSIONS
    if version not in supported and not (
        allow_newer and re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version)
        and tuple(map(int, version.split("."))) >= min(tuple(map(int, item.split("."))) for item in supported)
    ):
        raise RuntimeError(f"{app} {version}: restoration adapter is not verified for this version")
    return version


class CodexClient:
    def __init__(self, home: Path, sqlite_home: Path, cwd: Path):
        self.home, self.sqlite_home, self.cwd = home, sqlite_home, cwd
        self.process = None
        self.lines: queue.Queue = queue.Queue()
        self.serial = 0

    def __enter__(self):
        env = os.environ.copy()
        env.update(CODEX_HOME=str(self.home), CODEX_SQLITE_HOME=str(self.sqlite_home))
        command = [executable("codex"), "app-server", "--stdio", "-c", "sqlite_home=" + json.dumps(str(self.sqlite_home)),
                   "-c", "features.plugins=false", "-c", "analytics.enabled=false", "-c", "otel.exporter=\"none\""]
        self.process = subprocess.Popen(command, cwd=self.cwd, env=env, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                        stderr=subprocess.DEVNULL, **hidden_subprocess_kwargs())
        def read_lines():
            for line in self.process.stdout:
                try:
                    self.lines.put(json.loads(line))
                except ValueError:
                    continue
            self.lines.put(None)
        self.reader = threading.Thread(target=read_lines, daemon=True)
        self.reader.start()
        try:
            self.request("initialize", {"clientInfo": {"name": "audion_devops_tools", "title": "Audion DevOps Tools", "version": "2.1.0"},
                                        "capabilities": {"experimentalApi": True}})
            self.write({"method": "initialized"})
        except BaseException:
            self.__exit__(None, None, None)
            raise
        return self

    def write(self, value):
        self.process.stdin.write((json.dumps(value) + "\n").encode("utf-8"))
        self.process.stdin.flush()

    def request(self, method: str, params: dict, timeout: float = 30) -> dict[str, Any]:
        self.serial += 1
        identity = self.serial
        self.write({"id": identity, "method": method, "params": params})
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            try:
                reply = self.lines.get(timeout=max(0.01, deadline - time.monotonic()))
            except queue.Empty:
                break
            if reply is None:
                raise RuntimeError(f"Codex app-server exited during {method}")
            if reply.get("id") != identity:
                continue
            if "error" in reply:
                raise RuntimeError(f"Codex app-server rejected {method}: {reply['error'].get('code', 'unknown')}")
            return reply.get("result") or {}
        raise RuntimeError(f"Codex app-server timeout: {method}")

    def list_threads(self, archived: bool = False):
        cursor = None
        answer = []
        for page in range(1000):
            result = self.request("thread/list", {"limit": 100, "cursor": cursor, "archived": archived,
                "sourceKinds": ["cli", "vscode", "exec", "appServer", "unknown"], "useStateDbOnly": False})
            answer.extend(result.get("data") or [])
            cursor = result.get("nextCursor")
            if cursor is None:
                return answer
        raise RuntimeError("Codex thread listing did not finish")

    def __exit__(self, *unused):
        if self.process:
            try:
                self.process.stdin.close()
                self.process.wait(timeout=3)
            except (OSError, subprocess.TimeoutExpired):
                self.process.kill()
                self.process.wait(timeout=5)
            self.process.stdout.close()


def register_titles(home, sqlite_home, cwd, chats, allow_newer=False):
    """Only invoked for changed threads inside the import journal."""
    require_version("codex", allow_newer)
    with CodexClient(home, sqlite_home, cwd) as client:
        for chat in chats:
            if not chat.get("title"):
                continue
            args = {"threadId": chat["id"]}
            if chat["archived"]:
                client.request("thread/unarchive", args)
            try:
                client.request("thread/name/set", dict(args, name=chat["title"]))
            finally:
                if chat["archived"]:
                    client.request("thread/archive", args)


def codex_checks(home, sqlite_home, cwd, chats, allow_newer=False):
    """Fresh client. Do not send turns, edit titles or change archive flags."""
    require_version("codex", allow_newer)
    with CodexClient(home, sqlite_home, cwd) as client:
        lists = {flag: {item["id"]: item for item in client.list_threads(flag)} for flag in (False, True)}
        for chat in chats:
            args = {"threadId": chat["id"]}
            item = lists[bool(chat["archived"])].get(chat["id"])
            status = "not_listed"
            if item is not None:
                try:
                    thread = client.request("thread/read", dict(args, includeTurns=False)).get("thread") or {}
                    turns = client.request("thread/turns/list", dict(args, limit=1, itemsView="full"))
                    status = "unreadable"
                    if thread.get("id") == chat["id"] and turns.get("data"):
                        name = thread.get("name") or item.get("name")
                        project = thread.get("cwd") or item.get("cwd")
                        status = "codex_read"
                        if (chat.get("title") and name != chat["title"]) or (
                                chat.get("cwd") and (not project or Path(project) != Path(chat["cwd"]))):
                            status = "metadata"
                except RuntimeError:
                    status = "unreadable"
            yield chat["key"], status


def verify_codex(home: Path, sqlite_home: Path, cwd: Path, chats: list[dict], allow_newer: bool = False):
    checks = dict(codex_checks(home, sqlite_home, cwd, chats, allow_newer))
    for key, status in checks.items():
        if status not in {"codex_read", "metadata"}:
            raise RuntimeError(f"Restored Codex thread {status}: {key}")
    return checks


def verify_grok(home: Path, chats: list[dict], cwd: Path, allow_newer: bool = False) -> None:
    if allow_newer:
        require_version("grok", True)
    else:
        require_version("grok")
    env = os.environ.copy()
    env["GROK_HOME"] = str(home)
    for chat in chats:
        working = Path(chat.get("cwd") or cwd)
        result = subprocess.run([executable("grok"), "export", chat["id"]], env=env, cwd=working if working.is_dir() else cwd,
                                capture_output=True, timeout=30, **hidden_subprocess_kwargs())
        if result.returncode or not result.stdout.strip():
            raise RuntimeError(f"Grok cannot read restored session: {chat['id']}")
