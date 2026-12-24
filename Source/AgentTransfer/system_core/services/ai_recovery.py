"""Presentation-independent, offline checks. Never execute content from a backup."""
from __future__ import annotations

import json
import zipfile
from itertools import zip_longest
from pathlib import Path

from . import ai_catalog as catalog


def library(folder):
    # Discovery is intentionally cheap. A listed file is NOT a verified backup.
    items = []
    for path in folder.iterdir():
        if path.suffix.lower() not in {".zip", ".aibak"} and not path.is_dir():
            continue
        try:
            meta = path.stat()
            offline = bool(getattr(meta, "st_file_attributes", 0) & (0x1000 | 0x40000 | 0x400000))
            entry = dict(path=str(path), size=meta.st_size, updated=meta.st_mtime, count=-1, machine="", status="unchecked")
            if offline and path.is_dir():
                continue
            if offline:
                entry["status"] = "online"
            elif path.is_dir():
                if catalog.linked(path) or not (path / "manifest.json").is_file():
                    continue
                file = catalog.safe_path(path, "manifest.json", existing=True)
                if file.stat().st_size > 32 * 1024**2:
                    continue
                manifest = catalog.read_json(file)
            elif path.is_symlink():
                continue
            elif path.suffix.lower() == ".aibak":
                entry["status"] = "locked"
            else:
                with zipfile.ZipFile(path) as archive:
                    names = set(archive.namelist()) & {"manifest.json", "ai_backup/manifest.json"}
                    if len(names) != 1:
                        continue
                    info = archive.getinfo(names.pop())
                    if info.file_size > 32 * 1024**2:
                        continue
                    manifest = json.loads(archive.read(info))
            if entry["status"] == "unchecked":
                if manifest.get("schema_version") not in (1, 2, 3):
                    continue
                entry.update(machine=str(manifest.get("machine", ""))[:100],
                             count=len(manifest.get("catalog", {}).get("chats", [])) if "catalog" in manifest else -1)
            items.append(entry)
        except (OSError, ValueError, RuntimeError, TypeError, AttributeError, zipfile.BadZipFile):
            if path.name.startswith("Audion-AI-"):
                items.append(dict(path=str(path), status="unreadable", updated=0, size=0, count=-1, machine=""))
    return {"items": sorted(items, key=lambda x: x["updated"], reverse=True)}


def notes_only(entry):
    name = Path(entry["path"])
    return (entry["category"] in {"memory", "instructions"} and name.suffix.lower() == ".md"
            and not {"rollout_summaries", ".git", "sessions", "archived_sessions"}.intersection(p.casefold() for p in name.parts)
            and name.name.casefold() not in {"raw_memories.md", "memory_summary.md"})


def primary(chat, root):
    for name in chat["files"]:
        if chat["app"] == "grok" and name.endswith("/chat_history.jsonl"):
            return root / name
        if chat["app"] == "claude" and name.endswith("/" + chat["id"] + ".jsonl"):
            return root / name
        if chat["app"] == "codex" and name.endswith((".jsonl", ".jsonl.zst")):
            path = root / name
            if catalog.session_metadata(path, "codex").get("id") == chat["id"]:
                return path
    return None


def records(path):
    with catalog.transcript(path) as source:
        for line in source:
            if line.strip():
                row = json.loads(line)
                if not isinstance(row, dict):
                    raise ValueError("Invalid conversation record")
                yield row


def message(row, app):
    if app == "codex":
        if row.get("type") != "response_item":
            return ""
        obj = row.get("payload")
    else:
        obj = row.get("message", row)
    if not isinstance(obj, dict):
        return ""
    role = obj.get("role", row.get("type"))
    if role not in ("user", "assistant"):
        return ""
    content = obj.get("content", "")
    if isinstance(content, list):
        content = "\n".join(part["text"] for part in content if isinstance(part, dict)
                            and isinstance(part.get("text"), str))
    return f"{role}\n{content}" if isinstance(content, str) and content else ""


def view(loaded, key, query="", offset=0):
    chat = next((x for x in loaded["catalog"]["chats"] if x["key"] == key), None)
    if not chat:
        raise ValueError("Unknown conversation")
    path = primary(chat, loaded["root"])
    position, end = max(0, int(offset)), max(0, int(offset)) + 48000
    parts, total = [], 0
    partial = False
    try:
        if path:
            for row in records(path):
                value = message(row, chat["app"])
                if not value or query.casefold() not in value.casefold():
                    continue
                value += "\n\n"
                if total < end and total + len(value) > position:
                    parts.append(value[max(0, position-total):end-total])
                total += len(value)
                if total > end:
                    break
    except (ValueError, UnicodeError):
        # The original bytes stay in the archive. Display only complete records.
        partial = True
    return {"text": "".join(parts), "more": total > end, "partial": partial}


def check_chat(chat, root):
    """Check all records, not just the first 256 used for inventory."""
    count = 0
    try:
        path = primary(chat, root)
        if path:
            for row in records(path):
                if chat["app"] == "claude" and row.get("sessionId") not in (None, chat["id"]):
                    return "invalid", count
                if message(row, chat["app"]):
                    count += 1
        if not path or not chat["complete"] or chat["restore"] != "native":
            return "archive", count
        return ("readable" if count else "unknown"), count
    except (ValueError, OSError, RuntimeError, TypeError, AttributeError):
        return "invalid", count


def compare(local, incoming):
    # Strict event equality including tool calls, attachments and parent IDs.
    # A multi-file or non-linear session must never be treated as append-only.
    if len(local) != 1 or len(incoming) != 1 or not all(str(path).endswith((".jsonl", ".jsonl.zst")) for path in (local[0], incoming[0])):
        return {"relation": "different"}
    common = left = right = 0
    try:
        for a, b in zip_longest(records(local[0]), records(incoming[0])):
            left += int(a is not None)
            right += int(b is not None)
            if a is not None and b is not None and common == left-1 and catalog.canonical(a) == catalog.canonical(b):
                common += 1
    except (ValueError, OSError, RuntimeError):
        return {"relation": "unknown"}
    relation = "branches"
    if common and common == min(left, right):
        relation = "local_longer" if left > right else "backup_longer" if left < right else "equal_events"
    return dict(relation=relation, common=common, local=left, backup=right)


def chat_plan(chats, planned, local):
    groups = {}
    local_paths = {}
    for entry in local["files"]:
        if entry.get("chat"):
            local_paths.setdefault(entry["chat"], []).append(Path(entry["source"]))
    for item in planned:
        groups.setdefault(item["entry"].get("chat"), []).append(item)
    rows = []
    for chat in chats:
        key = chat["key"]
        files = groups[key]
        states = {item["state"] for item in files}
        state = next(s for s in ("CONFLICT", "REPLACE", "ADD", "SAME") if s in states)
        row = dict(key=key, state=state)
        if state in {"CONFLICT", "REPLACE"} and key in local_paths:
            row.update(compare(local_paths[key], [item["source"] for item in files]))
        rows.append(row)
    return rows
