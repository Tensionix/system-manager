from __future__ import annotations

import hashlib
import json
import os
import shutil
import sqlite3
import subprocess
import sys
import uuid
import zipfile
from urllib.parse import quote
from pathlib import Path
from types import SimpleNamespace
from contextlib import closing

import pytest
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'Source' / 'AgentTransfer'))

import zstandard
from transfer import run as bridge
from system_core.services import ai_catalog, ai_native, ai_transfer


ROOT = Path(__file__).resolve().parents[2]
KEEP = "11111111-1111-4111-8111-111111111111"
SKIP = "22222222-2222-4222-8222-222222222222"


def write_json(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value), encoding="utf-8")


def write_lines(path, values, compressed=False):
    path.parent.mkdir(parents=True, exist_ok=True)
    data = b"".join(ai_catalog.canonical(value) + b"\n" for value in values)
    path.write_bytes(zstandard.ZstdCompressor().compress(data) if compressed else data)


def claude_session(profile, identity, text="fixture conversation"):
    path = profile / "claude/projects/project" / f"{identity}.jsonl"
    write_lines(path, [{"type": "user", "sessionId": identity, "cwd": str(ROOT.parent), "timestamp": "2026-10-21T00:00:00Z",
                        "message": {"role": "user", "content": text}},
                       {"type": "assistant", "sessionId": identity, "message": {"role": "assistant", "content": [{"type": "text", "text": "Fixture reply"}]}}])
    return path


def codex_session(profile, identity, compressed=False, archived=False):
    folder = "archived_sessions" if archived else "sessions/2026/10/21"
    path = profile / "codex" / folder / (f"rollout-2026-10-21T00-00-00-{identity}.jsonl" + (".zst" if compressed else ""))
    write_lines(path, [
        {"timestamp": "2026-10-21T00:00:00.000Z", "type": "session_meta", "payload": {
            "id": identity, "timestamp": "2026-10-21T00:00:00.000Z", "cwd": str(profile), "originator": "codex_cli_rs",
            "cli_version": "0.163.0", "source": "cli", "model_provider": "openai"}},
        {"timestamp": "2026-10-21T00:00:01.000Z", "type": "event_msg", "payload": {"type": "user_message", "message": "Fixture question", "images": [], "local_images": [], "text_elements": []}},
        {"timestamp": "2026-10-21T00:00:01.000Z", "type": "response_item", "payload": {"type": "message", "role": "user", "content": [{"type": "input_text", "text": "Fixture question"}]}},
        {"timestamp": "2026-10-21T00:00:02.000Z", "type": "response_item", "payload": {"type": "message", "role": "assistant", "content": [{"type": "output_text", "text": "Fixture answer"}]}},
        {"timestamp": "2026-10-21T00:00:02.000Z", "type": "event_msg", "payload": {"type": "agent_message", "message": "Fixture answer", "phase": "final_answer"}}
    ], compressed)
    return path


def grok_session(profile, identity):
    folder = profile / "grok/sessions" / quote(str(ROOT.parent), safe="") / identity
    write_json(folder / "summary.json", {"info": {"id": identity, "cwd": str(ROOT.parent)}, "session_summary": "Fixture Grok conversation",
        "created_at": "2026-10-21T00:00:00Z", "updated_at": "2026-10-21T00:00:01Z", "chat_format_version": 1, "num_chat_messages": 2,
        "num_messages": 2, "agent_id": "ag1." + identity.replace("-", ""), "attempt_id": "at1." + identity.replace("-", ""), "current_model_id": "grok-4.7", "next_trace_turn": 0,
        "grok_home": str(profile / "grok"), "agent_name": "grok-build-plan", "sandbox_profile": "off", "reasoning_effort": "high"})
    write_lines(folder / "chat_history.jsonl", [{"type": "user", "content": "Fixture request"}, {"type": "assistant", "content": "Fixture response"}])
    write_lines(folder / "updates.jsonl", [{"timestamp": 1792540800000, "method": "session/update", "params": {
        "sessionId": identity, "update": {"sessionUpdate": kind, "content": {"type": "text", "text": text}}}}
        for kind, text in [("user_message_chunk", "Fixture request"), ("agent_message_chunk", "Fixture response")]])
    return folder


@pytest.fixture
def isolated(tmp_path, monkeypatch):
    def use(profile):
        monkeypatch.setenv("USERPROFILE", str(profile / "user"))
        monkeypatch.setenv("CLAUDE_CONFIG_DIR", str(profile / "claude"))
        monkeypatch.setenv("CODEX_HOME", str(profile / "codex"))
        monkeypatch.setenv("CODEX_SQLITE_HOME", str(profile / "sqlite"))
        monkeypatch.setenv("GROK_HOME", str(profile / "grok"))
        monkeypatch.setenv("APPDATA", str(profile / "roaming"))
        monkeypatch.setenv("LOCALAPPDATA", str(profile / "local"))
        return profile
    use(tmp_path / "source")
    return use


def context(tmp_path, **params):
    project = tmp_path / "project"
    project.mkdir(exist_ok=True)
    messages = []
    paths = SimpleNamespace(root=project, input=project / "input", output=project / "output", backup=project / "backup")
    return SimpleNamespace(paths=paths, operation=SimpleNamespace(parameters=params), log=messages.append,
                           progress=lambda value: None, cancelled=lambda: False, messages=messages)


def export(tmp_path, **params):
    active = context(tmp_path)
    result = ai_transfer.export_backup(active, {"selected_chats": [f"claude:{KEEP}"], "data_categories": [], "dry_run": False, **params})
    return Path(result["path"])


def tree_hash(root):
    return {str(path.relative_to(root)): hashlib.sha256(path.read_bytes()).hexdigest() for path in root.rglob("*") if path.is_file()}


def test_catalog_finds_cli_without_desktop_and_compressed_archives(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    claude_session(profile, KEEP)
    codex_session(profile, KEEP, compressed=True, archived=True)
    grok_session(profile, KEEP)
    data = ai_catalog.scan()
    assert {chat["key"] for chat in data["chats"]} == {f"claude:{KEEP}", f"codex:{KEEP}", f"grok:{KEEP}"}
    assert next(chat for chat in data["chats"] if chat["app"] == "codex")["archived"]
    assert all(chat["complete"] for chat in data["chats"])
    assert ai_catalog.live_chat_options(values={"chat_provider": "codex"})[0]["value"] == f"codex:{KEEP}"


def test_desktop_and_cli_are_one_chat_and_sidecars_travel_together(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    main = claude_session(profile, KEEP)
    write_lines(main.with_suffix("") / "subagents/agent.jsonl", [{"type": "assistant", "message": {"content": "Subagent"}}])
    write_json(profile / "roaming/Claude/claude-code-sessions/a/w/local_one.json", {"cliSessionId": KEEP, "title": "Actual Desktop title"})
    data = ai_catalog.scan()
    assert len(data["chats"]) == 1
    chat = data["chats"][0]
    assert set(chat["sources"]) == {"claude", "claude_desktop"}
    assert chat["title"] == "Actual Desktop title"
    assert len(chat["files"]) == 3
    bundle = export(tmp_path)
    assert len(ai_transfer.load_bundle(bundle)["catalog"]["chats"]) == 1


def test_explicit_empty_chat_selection_never_includes_conversations(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    claude_session(profile, KEEP)
    codex_session(profile, SKIP)
    write_json(profile / "claude/settings.json", {"theme": "fixture"})
    write_json(profile / "claude/.credentials.json", {"secret": "must-not-travel"})
    bundle = export(tmp_path, selected_chats=[], data_categories=["claude:settings"])
    loaded = ai_transfer.load_bundle(bundle)
    assert loaded["catalog"]["chats"] == []
    assert [entry["path"] for entry in loaded["manifest"]["files"]] == ["claude/settings.json"]
    assert "must-not-travel" not in (bundle / "manifest.json").read_text(encoding="utf-8")


def test_selected_chat_travels_without_other_data_and_unselected_metadata(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    claude_session(profile, KEEP, "selected title")
    claude_session(profile, SKIP, "PRIVATE-UNSELECTED-TITLE")
    bundle = export(tmp_path)
    assert SKIP not in (bundle / "manifest.json").read_text(encoding="utf-8")
    assert "PRIVATE-UNSELECTED-TITLE" not in (bundle / "manifest.json").read_text(encoding="utf-8")
    assert ai_transfer.load_bundle(bundle)["catalog"]["chats"][0]["key"] == f"claude:{KEEP}"


def test_custom_source_and_parent_ai_backup_are_honored(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    claude_session(profile, KEEP)
    bundle = export(tmp_path, output_path=str(tmp_path / "chosen"))
    assert ai_transfer.bundle_chat_options(tmp_path, {"input_path": str(bundle.parent)})[0]["value"] == f"claude:{KEEP}"


def test_preview_never_creates_profiles_or_publishes_backup(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    claude_session(profile, KEEP)
    active = context(tmp_path)
    result = ai_transfer.export_backup(active, {"selected_chats": [f"claude:{KEEP}"], "data_categories": [], "dry_run": True})
    assert result["dry_run"] and not active.paths.output.exists()
    bundle = export(tmp_path)
    target = isolated(tmp_path / "target")
    before = tree_hash(bundle)
    result = ai_transfer.import_backup(active, {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": [], "dry_run": True})
    assert result["counts"] == {"ADD": 1}
    assert tree_hash(bundle) == before
    assert not target.exists()


def test_import_preserves_unrelated_and_conflicts_by_default(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP, "incoming")
    bundle = export(tmp_path)
    target = isolated(tmp_path / "target")
    local = claude_session(target, KEEP, "local conflict")
    other = claude_session(target, SKIP, "unrelated")
    before = tree_hash(target)
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    result = ai_transfer.import_backup(context(tmp_path), {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": [], "dry_run": False})
    assert result["counts"] == {"CONFLICT": 1}
    assert tree_hash(target) == before
    assert local.exists() and other.exists()


def test_replacement_is_backed_up_and_failure_rolls_back(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP, "incoming")
    write_json(source / "claude/settings.json", {"theme": "incoming"})
    bundle = export(tmp_path, data_categories=["claude:settings"])
    target = isolated(tmp_path / "target")
    claude_session(target, KEEP, "local")
    write_json(target / "claude/settings.json", {"theme": "local"})
    before = tree_hash(target)
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    active = context(tmp_path)
    counter = iter([False, True])
    active.cancelled = lambda: next(counter)
    with pytest.raises(RuntimeError, match="cancelled"):
        ai_transfer.import_backup(active, {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": ["claude:settings"],
                                         "dry_run": False, "overwrite_conflicts": True, "overwrite_profile": True})
    assert tree_hash(target) == before
    journal = next(active.paths.backup.glob("*/journal.json"))
    assert json.loads(journal.read_text(encoding="utf-8"))["status"] == "rolled_back"


@pytest.mark.parametrize("mutation", ["file", "category", "catalog", "traversal", "duplicate"])
def test_tampered_backups_are_rejected_before_profile_write(tmp_path, isolated, mutation):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP)
    bundle = export(tmp_path)
    manifest_file = bundle / "manifest.json"
    manifest = json.loads(manifest_file.read_text(encoding="utf-8"))
    if mutation == "file":
        (bundle / manifest["files"][0]["path"]).write_text("changed", encoding="utf-8")
    elif mutation == "category":
        manifest["files"][0]["category"] = "settings"
    elif mutation == "catalog":
        manifest["catalog"]["chats"][0]["title"] = "tampered"
    elif mutation == "traversal":
        manifest["files"][0]["path"] = "../escape"
    elif mutation == "duplicate":
        manifest["files"].append(manifest["files"][0])
    manifest_file.write_text(json.dumps(manifest), encoding="utf-8")
    target = isolated(tmp_path / "target")
    with pytest.raises(ValueError):
        ai_transfer.import_backup(context(tmp_path), {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": [], "dry_run": False})
    assert not target.exists()


def test_failed_export_preserves_previous_bundle(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP)
    bundle = export(tmp_path)
    before = tree_hash(bundle)
    def fail(*args):
        raise OSError("fixture write failure")
    monkeypatch.setattr(ai_transfer, "snapshot_file", fail)
    with pytest.raises(OSError):
        export(tmp_path)
    assert tree_hash(bundle) == before


def test_unknown_selection_and_profile_overlap_fail(tmp_path, isolated):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP)
    with pytest.raises(ValueError, match="Unknown selected chat"):
        export(tmp_path, selected_chats=["codex:missing"])
    with pytest.raises(ValueError, match="overlaps"):
        export(tmp_path, output_path=str(source / "claude"))


@pytest.mark.skipif(shutil.which("codex") is None, reason="Codex CLI is not installed")
def test_native_codex_lists_and_reads_restored_plain_and_compressed_sessions(tmp_path, isolated):
    profile = isolated(tmp_path / "native")
    profile.mkdir(parents=True, exist_ok=True)
    codex_session(profile, KEEP)
    codex_session(profile, SKIP, compressed=True, archived=True)
    data = ai_catalog.scan()
    ai_native.verify_codex(profile / "codex", profile / "sqlite", profile, data["chats"], allow_newer=True)
    with ai_native.CodexClient(profile / "codex", profile / "sqlite", profile) as client:
        plain = client.request("thread/read", {"threadId": KEEP, "includeTurns": True})
        archived = client.request("thread/read", {"threadId": SKIP, "includeTurns": True})
    assert plain["thread"]["id"] == KEEP and archived["thread"]["id"] == SKIP
    assert "Fixture answer" in json.dumps(plain) and "Fixture answer" in json.dumps(archived)


@pytest.mark.skipif(shutil.which("grok") is None, reason="Grok CLI is not installed")
def test_native_grok_detects_restored_session(tmp_path, isolated):
    profile = isolated(tmp_path / "native-grok")
    grok_session(profile, KEEP)
    ai_native.verify_grok(profile / "grok", ai_catalog.scan()["chats"], profile, allow_newer=True)


def test_path_mapping_changes_metadata_and_folder_but_not_messages(tmp_path, isolated, monkeypatch):
    profile = isolated(tmp_path / "source")
    source = claude_session(profile, KEEP, str(ROOT.parent))
    bundle = export(tmp_path)
    target = isolated(tmp_path / "target")
    destination_project = ROOT
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    result = ai_transfer.import_backup(context(tmp_path), {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": [],
        "dry_run": False, "path_map": {str(ROOT.parent): str(destination_project)}})
    restored = next((target / "claude/projects").glob("*/*.jsonl"))
    row = json.loads(restored.read_text(encoding="utf-8").splitlines()[0])
    assert row["cwd"] == str(destination_project)
    assert row["message"]["content"] == str(ROOT.parent)
    assert json.loads(source.read_text(encoding="utf-8").splitlines()[0])["cwd"] == str(ROOT.parent)
    assert result["counts"] == {"ADD": 1}


def test_preview_token_rejects_changed_backup_before_writes(tmp_path, isolated):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP)
    bundle = export(tmp_path)
    target = isolated(tmp_path / "target")
    params = {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": [], "dry_run": True}
    preview = ai_transfer.import_backup(context(tmp_path), params)
    manifest_path = bundle / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    manifest["created_utc"] = "2026-10-22T00:00:00Z"
    manifest_path.write_text(json.dumps(manifest), encoding="utf-8")
    with pytest.raises(ValueError, match="changed"):
        ai_transfer.import_backup(context(tmp_path), dict(params, dry_run=False, ai_plan_token=preview["plan_token"]))
    assert not target.exists()


def test_legacy_without_manifest_requires_explicit_permission(tmp_path, isolated):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP)
    bundle = export(tmp_path)
    (bundle / "manifest.json").unlink()
    with pytest.raises(ValueError):
        ai_transfer.load_bundle(bundle)
    loaded = ai_transfer.load_bundle(bundle, allow_legacy=True)
    assert loaded["unverified_legacy"] and loaded["catalog"]["chats"][0]["key"] == f"claude:{KEEP}"


@pytest.mark.skipif(shutil.which("codex") is None, reason="Codex CLI is not installed")
def test_native_codex_failure_rolls_back_and_preserves_other_threads(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path / "source")
    source.mkdir(parents=True)
    codex_session(source, KEEP)
    bundle = export(tmp_path, selected_chats=[f"codex:{KEEP}"])
    target = isolated(tmp_path / "target")
    target.mkdir(parents=True)
    codex_session(target, SKIP)
    ai_native.verify_codex(target / "codex", target / "sqlite", target, ai_catalog.scan()["chats"], allow_newer=True)
    before = tree_hash(target)
    native = ai_native.verify_codex
    def fail_after_native(*args, **kwargs):
        native(*args, **kwargs)
        raise RuntimeError("fixture native verification failure")
    monkeypatch.setattr(ai_native, "verify_codex", fail_after_native)
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    with pytest.raises(RuntimeError, match="fixture"):
        ai_transfer.import_backup(context(tmp_path), {"input_path": str(bundle), "selected_chats": [f"codex:{KEEP}"], "data_categories": [], "dry_run": False, "allow_newer": True})
    assert tree_hash(target) == before


def test_readonly_sqlite_snapshot_reads_wal_without_changing_profile(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    directory = profile / "sqlite"
    directory.mkdir(parents=True)
    database = directory / "memories_1.sqlite"
    with closing(sqlite3.connect(database)) as live:
        live.execute("PRAGMA journal_mode=WAL")
        live.execute("PRAGMA wal_autocheckpoint=0")
        live.execute("CREATE TABLE facts (value TEXT)")
        live.execute("INSERT INTO facts VALUES ('fixture memory')")
        live.commit()
        before = tree_hash(profile)
        with ai_catalog.readonly_database(database) as reader:
            assert reader.execute("SELECT value FROM facts").fetchone()[0] == "fixture memory"
        assert tree_hash(profile) == before
        bundle = export(tmp_path, selected_chats=[], data_categories=["codex:memory"])
        with closing(sqlite3.connect(bundle / "codex_sqlite/memories_1.sqlite")) as reader:
            assert reader.execute("SELECT value FROM facts").fetchone()[0] == "fixture memory"
        assert tree_hash(profile) == before


def test_recovery_preview_preserves_later_changes_and_explicit_rollback_works(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP)
    bundle = export(tmp_path)
    target = isolated(tmp_path / "target")
    claude_session(target, SKIP, "unrelated")
    before = tree_hash(target)
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    active = context(tmp_path)
    result = ai_transfer.import_backup(active, {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": [], "dry_run": False})
    restored = target / "claude/projects/project" / f"{KEEP}.jsonl"
    restored.write_text("later local edit", encoding="utf-8")
    plan = ai_transfer.rollback_import(active, {"journal_path": result["journal"], "dry_run": True})
    assert plan["counts"] == {"CONFLICT": 1}
    with pytest.raises(ValueError, match="changed"):
        ai_transfer.rollback_import(active, {"journal_path": result["journal"], "dry_run": False})
    ai_transfer.rollback_import(active, {"journal_path": result["journal"], "dry_run": False, "overwrite_conflicts": True})
    assert tree_hash(target) == before


def test_inventory_options_cache_is_shared_and_refresh_bypasses_it(tmp_path, isolated, monkeypatch):
    profile = isolated(tmp_path / "source")
    claude_session(profile, KEEP)
    original = ai_catalog.scan
    calls = []
    def counted():
        calls.append(True)
        return original()
    monkeypatch.setattr(ai_catalog, "scan", counted)
    assert len(ai_catalog.scan_options(tmp_path)["chats"]) == 1
    claude_session(profile, SKIP)
    assert len(ai_catalog.scan_options(tmp_path)["chats"]) == 1
    assert len(ai_catalog.scan_options(tmp_path, {"_refresh_options": True})["chats"]) == 2
    assert len(calls) == 2


def test_durable_journal_recovers_after_process_exit(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path / "source")
    claude_session(source, KEEP, "incoming")
    write_json(source / "claude/settings.json", {"theme": "incoming"})
    bundle = export(tmp_path, data_categories=["claude:settings"])
    target = isolated(tmp_path / "target")
    claude_session(target, KEEP, "original local")
    write_json(target / "claude/settings.json", {"theme": "original local"})
    before = tree_hash(target)
    parameters = {"input_path": str(bundle), "selected_chats": [f"claude:{KEEP}"], "data_categories": ["claude:settings"],
                  "dry_run": False, "overwrite_conflicts": True, "overwrite_profile": True}
    script = """
import json, os, sys
from pathlib import Path
sys.path.insert(0, str(Path.cwd()))
from test_agent_transfer import context
from system_core.services import ai_transfer
active = context(Path(sys.argv[1]))
counter = {"calls": 0}
def interrupted():
    counter["calls"] += 1
    if counter["calls"] == 2:
        os._exit(91)
    return False
active.cancelled = interrupted
ai_transfer.processes_stopped = lambda apps: None
ai_transfer.import_backup(active, json.loads(sys.argv[2]))
raise SystemExit(2)
"""
    result = subprocess.run([sys.executable, "-X", "utf8", "-c", script, str(tmp_path), json.dumps(parameters)],
                            cwd=Path(__file__).parent, env=os.environ.copy(), capture_output=True, timeout=30)
    assert result.returncode == 91, result.stderr.decode("utf-8", errors="replace")
    assert tree_hash(target) != before
    active = context(tmp_path)
    journal = next(active.paths.backup.glob("*/journal.json"))
    assert json.loads(journal.read_text(encoding="utf-8"))["status"] == "applying"
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    ai_transfer.rollback_import(active, {"journal_path": str(journal), "dry_run": False})
    assert tree_hash(target) == before


def test_essential_preset_leaves_out_only_what_codex_installs_itself():
    assert "codex:plugins" not in ai_catalog.ESSENTIAL
    assert {"claude:plugins", "claude:memory", "codex:memory", "codex:skills", "codex:automations"} <= set(ai_catalog.ESSENTIAL)
    assert "codex:plugins" in ai_catalog.ALL_CATEGORIES


def request(tmp_path, command, path, **parameters):
    return {"command": command, "path": str(path), "state": str(tmp_path / "bridge-state"),
            "job": str(uuid.uuid4()), **parameters}


@pytest.mark.parametrize("schema", [1, 2])
def test_bridge_reads_old_manifest_without_opening_sign_in_data(tmp_path, isolated, monkeypatch, schema):
    target = isolated(tmp_path / "target")
    root = tmp_path / "old" / "ai_backup"
    memory_name = "claude/projects/project/memory/note.md"
    memory = b"fixture memory\n"
    secret_name = "codex/auth.json"
    sentinel = b"synthetic sign-in sentinel"
    for name, value in ((memory_name, memory), (secret_name, sentinel)):
        file = root / name
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(value)
    write_json(root / "manifest.json", {"schema_version": schema, "includes_auth": True, "files": [
        {"path": memory_name, "category": "essential", "size": len(memory), "sha256": hashlib.sha256(memory).hexdigest()},
        {"path": secret_name, "category": "auth", "size": len(sentinel), "sha256": "0" * 64},
    ]})
    archive_path = tmp_path / "old.zip"
    with zipfile.ZipFile(archive_path, "w") as archive:
        archive.write(root, "ai_backup")
        for item in root.rglob("*"):
            archive.write(item, item.relative_to(root.parent).as_posix())
        archive.writestr("ai_backup/BACKUP_INFO.txt", "legacy fixture")
    digest = ai_catalog.digest
    member_open = zipfile.ZipFile.open

    def checked_digest(path):
        assert path.name != "auth.json"
        return digest(path)

    def checked_open(opened, name, *args, **kwargs):
        assert not getattr(name, "filename", name).endswith("/auth.json")
        return member_open(opened, name, *args, **kwargs)

    monkeypatch.setattr(ai_catalog, "digest", checked_digest)
    monkeypatch.setattr(zipfile.ZipFile, "open", checked_open)
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    for source in (root.parent, archive_path):
        assert [item["key"] for item in bridge(request(tmp_path, "inspect", source))["categories"]] == ["claude:memory"]
    action = request(tmp_path, "import", archive_path, categories=["claude:memory"])
    preview = bridge(action)
    assert preview["counts"] == {"ADD": 1}
    bridge(dict(action, preview=False, plan_token=preview["plan_token"]))
    assert (target / memory_name).read_bytes() == memory and not (target / secret_name).exists()


def test_bridge_merges_mapped_memory_indexes_and_rolls_back(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path / "source")
    old_project = str(tmp_path / "old-project")
    new_project = str(tmp_path / "new-project")
    old_slug, new_slug = (ai_catalog.re.sub(r"[^a-zA-Z0-9]", "-", path) for path in (old_project, new_project))
    incoming = source / "claude/projects" / old_slug / "memory"
    incoming.mkdir(parents=True)
    (incoming / "MEMORY.md").write_text("# Incoming\n- [a](existing.md)\n- [b](added.md)\n- [b again](added.md)\n- [c](missing.md)\n", encoding="utf-8")
    (incoming / "existing.md").write_text("incoming conflict", encoding="utf-8")
    (incoming / "added.md").write_text("incoming new note", encoding="utf-8")
    archive = tmp_path / "memory.zip"
    create = request(tmp_path, "export", archive, chats=[], categories=["claude:memory"])
    preview = bridge(create)
    assert not archive.exists() and preview["files"] == 3
    bridge(dict(create, preview=False, plan_token=preview["plan_token"]))

    target = isolated(tmp_path / "target")
    notes = target / "claude/projects" / new_slug / "memory"
    notes.mkdir(parents=True)
    index = notes / "MEMORY.md"
    old_index = b"\xef\xbb\xbf# Local\r\n- [local](existing.md)\r\n"
    index.write_bytes(old_index)
    (notes / "existing.md").write_text("local note", encoding="utf-8")
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    restore = request(tmp_path, "import", archive, categories=["claude:memory"], merge_memory=True,
                      mapping={old_project: new_project})
    preview = bridge(restore)
    assert preview["counts"] == {"MERGE": 1, "ADD": 1, "CONFLICT": 1}
    assert index.read_bytes() == old_index and not (notes / "added.md").exists()
    with pytest.raises(ValueError, match="changed"):
        bridge(dict(restore, preview=False, plan_token=preview["plan_token"], merge_memory=False))
    result = bridge(dict(restore, preview=False, plan_token=preview["plan_token"]))
    assert index.read_bytes() == old_index + b"\r\n- [b](added.md)\r\n"
    assert (notes / "existing.md").read_text(encoding="utf-8") == "local note"
    assert (notes / "added.md").read_text(encoding="utf-8") == "incoming new note"
    undo = request(tmp_path, "rollback", result["journal"])
    assert bridge(undo)["counts"] == {"RESTORE": 1, "REMOVE": 1}
    assert bridge(dict(undo, preview=False))["status"] == "rolled_back"
    assert index.read_bytes() == old_index and not (notes / "added.md").exists()


def apply_bridge(req):
    plan = bridge(req)
    return bridge(dict(req, preview=False, plan_token=plan["plan_token"]))


def test_recovery_library_after_clean_install_and_offline_read(tmp_path, isolated, monkeypatch):
    profile = isolated(tmp_path / "source")
    claude_session(profile, KEEP, "Unique needle")
    codex_session(profile, SKIP, True, True)
    folder = tmp_path / "external"
    folder.mkdir()
    dest = folder / "any name.zip"
    req = request(tmp_path, "export", dest, chats=["claude:"+KEEP, "codex:"+SKIP])
    assert apply_bridge(req)["verified"]
    (folder / "partial.tmp").write_bytes(b"partial")
    target = isolated(tmp_path / "new")
    new = tmp_path / "fresh"
    assert bridge(request(new, "library", folder))["items"][0]["count"] == 2
    result = bridge(request(new, "inspect", dest))
    assert {row["check"] for row in result["chats"]} == {"readable"}
    assert "needle" in bridge(request(new, "view", dest, chat="claude:"+KEEP, query="NEED"))["text"]
    assert "Fixture answer" in bridge(request(new, "view", dest, chat="codex:"+SKIP))["text"]
    assert not target.exists()
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    local = claude_session(target, SKIP, "unrelated")
    action = request(new, "import", dest, chats=["claude:"+KEEP], fingerprint=result["fingerprint"])
    assert apply_bridge(action)["restored"] == 1
    before = tree_hash(target)
    for unused in range(10):
        assert apply_bridge(action)["conversations"][0]["state"] == "SAME"
    assert tree_hash(target) == before and local.exists()
    with pytest.raises(ValueError, match="changed"):
        bridge(dict(action, fingerprint="a"*64))


def test_conflicting_branch_protected_and_reported(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    file = claude_session(profile, KEEP)
    original = file.read_bytes()
    file.write_bytes(original+b'{"type":"user","message":{"content":"new"}}\n')
    dest = tmp_path / "conflict.zip"
    key = "claude:"+KEEP
    apply_bridge(request(tmp_path, "export", dest, chats=[key]))
    target = isolated(tmp_path / "other")
    local = claude_session(target, KEEP)
    req = request(tmp_path, "import", dest, chats=[key])
    assert bridge(req)["conversations"][0]["relation"] == "backup_longer"
    local.write_bytes(original+b'{"type":"user","message":{"content":"different"}}\n')
    row = apply_bridge(req)["conversations"][0]
    assert row["relation"] == "branches" and row["common"] == 2 and row["state"] == "CONFLICT"
    assert b"different" in local.read_bytes()


def test_notes_only_and_failed_readback(tmp_path, isolated, monkeypatch):
    import transfer
    source = isolated(tmp_path / "notes")
    claude_session(source, KEEP)
    for name in ("note.md", "raw_memories.md", "memory_summary.md", "rollout_summaries/dialog.md", "data.db"):
        path = source / "codex/memories" / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("test")
    req = request(tmp_path, "export", tmp_path/"notes.zip", categories=["codex:memory"], notes_only=True)
    assert apply_bridge(req)["files"] == 1
    assert zipfile.ZipFile(req["path"]).namelist() == ["codex/memories/note.md", "manifest.json"]
    def broken(*args):
        raise ValueError("read-back failed")
    monkeypatch.setattr(transfer, "verify_saved", broken)
    with pytest.raises(ValueError, match="read-back"):
        apply_bridge(dict(req, path=str(tmp_path/"fail.zip")))
    assert not (tmp_path/"fail.zip").exists()


@pytest.mark.skipif(shutil.which("codex") is None, reason="Codex CLI is not installed")
def test_restore_and_recheck_native_codex_without_writing_turns(tmp_path, isolated, monkeypatch):
    profile = isolated(tmp_path / "codex-source")
    codex_session(profile, KEEP)
    codex_session(profile, SKIP, True, True)
    dest = tmp_path / "codex.zip"
    keys = ["codex:"+KEEP, "codex:"+SKIP]
    apply_bridge(request(tmp_path, "export", dest, chats=keys))
    target = isolated(tmp_path / "clean")
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    req = request(tmp_path, "import", dest, chats=keys, allow_newer=True)
    result = apply_bridge(req)
    assert result["restored"] == 2
    before = {p:ai_catalog.digest(p) for p in (target/"codex").rglob("rollout*") if p.is_file()}
    assert len(before) == 2
    assert bridge(req)["counts"] == {"SAME": 2}
    checked = bridge(dict(req, command="diagnose"))
    assert [row["check"] for row in checked["conversations"]] == ["codex_read"]*2
    assert all(ai_catalog.digest(p)==sha for p,sha in before.items())


def test_safe_nested_links_and_multiple_notes_per_line():
    line = "- [one](notes/a.md) · [two](<Two Words.md>) · [outside](../elsewhere.md) · [url](https://example.test/a.md)"
    assert list(ai_transfer.memory_links(line)) == [("notes/a.md", "- [one](notes/a.md)"), ("Two Words.md", "- [two](<Two Words.md>)")]


def test_archive_checks_the_tail_of_a_chat(tmp_path, isolated):
    profile = isolated(tmp_path / "source")
    file = claude_session(profile, KEEP)
    with file.open("ab") as stream:
        stream.write(b"{}\n"*270 + b'{"type":')
    dest = tmp_path / "damaged.zip"
    req = request(tmp_path, "export", dest, chats=["claude:"+KEEP])
    saved = apply_bridge(req)
    assert saved["archive_verified"] and not saved["verified"] and not saved["client_checked"]
    assert saved["conversations"][0]["check"] == "invalid"
    target = isolated(tmp_path / "clean")
    inspection = bridge(dict(req, command="inspect"))
    readable = bridge(dict(req, command="view", fingerprint=inspection["fingerprint"], chat="claude:"+KEEP))
    assert readable["partial"] and "Fixture reply" in readable["text"]
    item = inspection["chats"][0]
    assert item["check"] == "invalid" and not item["complete"]
    with pytest.raises(ValueError, match="Damaged"):
        bridge(dict(req, command="import"))
    assert not target.exists()


def test_stale_backup_and_changed_destination_blocked(tmp_path, isolated, monkeypatch):
    profile = isolated(tmp_path/"main")
    claude_session(profile, KEEP)
    req = request(tmp_path, "export", tmp_path/"main.zip", chats=["claude:"+KEEP])
    plan = bridge(req)
    with pytest.raises(ValueError, match="changed"):
        bridge(dict(req, path=str(tmp_path/"other.zip"), preview=False, plan_token=plan["plan_token"]))
    apply_bridge(req)
    target = isolated(tmp_path/"new")
    action = dict(req, command="import")
    plan = bridge(action)
    local = claude_session(target, KEEP, "unrelated work")
    before = local.read_bytes()
    with pytest.raises(ValueError, match="changed"):
        bridge(dict(action, preview=False, plan_token=plan["plan_token"]))
    assert local.read_bytes() == before


def test_same_identity_in_a_different_project_is_not_duplicated(tmp_path, isolated):
    source = isolated(tmp_path/"source")
    claude_session(source, KEEP)
    dest = tmp_path/"two-projects.zip"
    req = request(tmp_path, "export", dest, chats=["claude:"+KEEP])
    apply_bridge(req)
    target = isolated(tmp_path/"new")
    local = claude_session(target, KEEP)
    local.parent.rename(local.parent.with_name("second-project"))
    before = tree_hash(target)
    result = apply_bridge(dict(req, command="import", overwrite=True))
    assert result["counts"] == {"CONFLICT": 1}
    assert tree_hash(target) == before


@pytest.mark.skipif(shutil.which("grok") is None, reason="Grok CLI is not installed")
def test_restore_and_recheck_grok(tmp_path, isolated, monkeypatch):
    profile = isolated(tmp_path/"source")
    grok_session(profile, KEEP)
    req = request(tmp_path, "export", tmp_path/"grok.zip", chats=["grok:"+KEEP])
    apply_bridge(req)
    isolated(tmp_path/"new")
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    answer = apply_bridge(dict(req, command="import", allow_newer=True))
    assert answer["conversations"][0]["check"] == "grok_read"
    checked = bridge(dict(req, command="diagnose", allow_newer=True))
    assert checked["conversations"][0]["check"] == "grok_read"


@pytest.mark.parametrize("base", ["roaming/Claude", "local/Claude-Data/Claude_pzs8sxrjxfjjc"])
def test_desktop_without_matching_cli_is_archive_only(tmp_path, isolated, base):
    source = isolated(tmp_path/"source")
    write_json(source/base/"claude-code-sessions/a/w/local_orphan.json", {"cliSessionId":KEEP, "title":"Orphan"})
    chat = ai_catalog.scan()["chats"][0]
    assert chat["app"] == "claude_desktop" and not chat["complete"]
    req = request(tmp_path, "export", tmp_path/"orphan.zip", chats=[chat["key"]])
    apply_bridge(req)
    assert bridge(dict(req, command="inspect"))["chats"][0]["check"] == "archive"
    with pytest.raises(ValueError):
        bridge(dict(req, command="import"))


@pytest.mark.parametrize("phase", ["late_add", "cancel", "late_replace", "after_write"])
def test_review_concurrent_edit_survives(tmp_path, isolated, monkeypatch, phase):
    source = isolated(tmp_path/"source")
    claude_session(source, KEEP)
    bundle = export(tmp_path)
    target = isolated(tmp_path/"new")
    path = target/"claude/projects/project"/(KEEP+".jsonl")
    if phase == "late_replace":
        claude_session(target, KEEP, "original")
    active = context(tmp_path)
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    calls = 0
    def race():
        nonlocal calls
        calls += 1
        if calls == (2 if phase == "after_write" else 1):
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"new local content")
            return phase in {"cancel", "after_write"}
        return False
    active.cancelled = race
    try:
        ai_transfer.import_backup(active, {"input_path":str(bundle),"dry_run":False,"data_categories":[],
            "selected_chats":["claude:"+KEEP], "overwrite_conflicts":True})
    except (ValueError, RuntimeError, FileExistsError):
        pass
    assert path.is_file() and path.read_bytes() == b"new local content"


@pytest.mark.parametrize("mapped", [False, True])
def test_review_chat_replace_does_not_replace_memory(tmp_path, isolated, monkeypatch, mapped):
    source = isolated(tmp_path/"source")
    claude_session(source, KEEP)
    note = Path("codex/memories/note.md")
    (source/note).parent.mkdir(parents=True)
    (source/note).write_text("old")
    req = request(tmp_path, "export", tmp_path/"backup.zip", chats=["claude:"+KEEP], categories=["codex:memory"])
    apply_bridge(req)
    target = isolated(tmp_path/"target")
    local = claude_session(target, KEEP, "changed")
    (target/note).parent.mkdir(parents=True)
    (target/note).write_text("new")
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    mapping = {str(ROOT.parent):str(tmp_path)} if mapped else {}
    result = apply_bridge(dict(req, command="import", overwrite=True, mapping=mapping))
    assert (target/note).read_text()=="new"
    assert result["conversations"][0]["state"] == ("CONFLICT" if mapped else "REPLACE")
    assert ("changed" in local.read_text()) == mapped


def test_review_profile_replace_preserves_conflicting_chat(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path/"src")
    claude_session(source, KEEP)
    claude_session(source, SKIP)
    note = Path("codex/memories/note.md")
    (source/note).parent.mkdir(parents=True)
    (source/note).write_text("archive note")
    req = request(tmp_path, "export", tmp_path/"mixed.zip",
                  chats=["claude:"+KEEP, "claude:"+SKIP], categories=["codex:memory"])
    apply_bridge(req)
    target = isolated(tmp_path/"dst")
    local = claude_session(target, KEEP, "local conversation")
    (target/note).parent.mkdir(parents=True)
    (target/note).write_text("local note")
    monkeypatch.setattr(ai_transfer, "processes_stopped", lambda apps: None)
    result = apply_bridge(dict(req, command="import", overwrite_profile=True))
    assert {row["key"]: row["state"] for row in result["conversations"]} == {
        "claude:"+KEEP: "CONFLICT", "claude:"+SKIP: "ADD"}
    assert "local conversation" in local.read_text()
    assert (target/note).read_text() == "archive note"


def test_review_fast_view_and_fresh_import(tmp_path, isolated, monkeypatch):
    source = isolated(tmp_path/"src")
    claude_session(source, KEEP, "needle")
    claude_session(source, SKIP)
    note = source/"codex/memories/note.md"
    note.parent.mkdir(parents=True)
    note.write_text("test data")
    req = request(tmp_path, "export", tmp_path/"archive.zip", chats=["claude:"+KEEP,"claude:"+SKIP], categories=["codex:memory"])
    apply_bridge(req)
    inspection = bridge(dict(req,command="inspect"))
    isolated(tmp_path/"target")
    seen = []
    original = zipfile.ZipFile.open
    def track(archive, item, *args, **kwargs):
        seen.append(getattr(item,"filename",item))
        return original(archive, item, *args, **kwargs)
    monkeypatch.setattr(zipfile.ZipFile, "open", track)
    view = dict(req, command="view", chat="claude:"+KEEP, fingerprint=inspection["fingerprint"],stamp=inspection["stamp"])
    for query in ("", "needle"):
        assert "needle" in bridge(dict(view, query=query))["text"]
    assert len(seen)==4 and all(name=="manifest.json" or KEEP in name for name in seen)
    bridge(dict(view, command="import"))
    assert any("note.md" in name for name in seen) and any(SKIP in name for name in seen)
    with Path(req["path"]).open("ab") as stream:
        stream.write(b"x")
    with pytest.raises(ValueError,match="changed"):
        bridge(view)
