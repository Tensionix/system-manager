"""Local bridge between the Dev Manager window and the AI transfer engine."""

import hashlib
import json
import subprocess
import os
import shutil
import stat
import sys
import tempfile
import uuid
import zipfile
from contextlib import contextmanager
from pathlib import Path
from types import SimpleNamespace

from system_core.services import ai_catalog as catalog, ai_transfer as transfer, ai_native, ai_recovery


DEFAULT_CATEGORIES = {"memory", "instructions", "skills"}


def inventory(data):
    return {
        "chats": [{key: chat[key] for key in ("key", "app", "title", "cwd", "updated", "archived", "complete", "restore", "size")}
                  for chat in data["chats"]],
        "categories": [dict(item, default=item["category"] in DEFAULT_CATEGORIES)
                       for item in data["categories"] if item["count"] and item["category"] != "cache"],
        "sources": [{key: source[key] for key in ("app", "state", "chats", "size")} for source in data["sources"]],
        "warnings": len(data.get("warnings", [])),
    }


def manifest_paths(manifest):
    schema = manifest.get("schema_version")
    if schema not in (1, 2, 3):
        raise ValueError("Choose an AI backup with a format 1–3 manifest / Выбери копию AI с описью формата 1–3")
    files = manifest.get("files")
    if not isinstance(files, list) or not files:
        raise ValueError("Backup has no file inventory")
    paths = {}
    seen = set()
    skipped = set()
    for item in files:
        if not isinstance(item, dict) or not isinstance(item.get("path"), str) or type(item.get("size")) is not int or item["size"] < 0:
            raise ValueError("Invalid backup file inventory")
        name = item["path"]
        if name.casefold() in seen or name.casefold() in {"manifest.json", "backup_info.txt"} or "\\" in name:
            raise ValueError("Duplicate or invalid file path in backup")
        seen.add(name.casefold())
        paths[name] = item["size"]
        if schema < 3 and not transfer.legacy_supported(item):
            skipped.add(name)
    if schema == 3 and (manifest.get("includes_auth") or any(not transfer.legacy_supported(item) for item in files)):
        raise ValueError("Choose a format 3 backup without sign-in data / Выбери копию формата 3 без данных входа")
    return schema, paths, skipped


@contextmanager
def bundle(source, state, selected=None):
    if source.is_dir():
        root = transfer.pick_bundle(source)
        manifest_paths(catalog.read_json(catalog.safe_path(root, "manifest.json", existing=True)))
        yield root
        return
    with zipfile.ZipFile(source) as archive, tempfile.TemporaryDirectory(prefix="bundle-", dir=state) as work:
        root = Path(work)
        names = set(archive.namelist())
        inventories = names & {"manifest.json", "ai_backup/manifest.json"}
        if len(inventories) != 1:
            raise ValueError("The ZIP must contain one AI manifest / В ZIP должна быть одна опись AI")
        manifest_name = inventories.pop()
        prefix = manifest_name.removesuffix("manifest.json")
        manifest = archive.getinfo(manifest_name)
        if manifest.file_size > 32 * 1024**2:
            raise ValueError("Backup inventory is too large")
        raw = archive.read(manifest)
        data = json.loads(raw)
        schema, paths, skipped = manifest_paths(data)
        wanted = None
        if selected and schema == 3:
            if hashlib.sha256(raw).hexdigest() != selected["fingerprint"]:
                raise ValueError("Backup changed since inspection / Открой изменённую копию заново")
            chat = next((c for c in data["catalog"]["chats"] if c["key"] == selected["chat"]), None)
            if not chat:
                raise ValueError("Unknown conversation")
            wanted = set(chat["files"])
            if not wanted or not wanted.issubset(paths):
                raise ValueError("Missing chat data")
            hashes = {x["path"]: x["sha256"] for x in data["files"]
                      if x["category"] == "chat" and x["chat"] == chat["key"]}
            if set(hashes) != wanted:
                raise ValueError("Chat dependency mismatch")
            selected["catalog"] = {"chats": [chat]}
        paths["manifest.json"] = manifest.file_size
        directories = {prefix + str(parent).replace("\\", "/") + "/" for path in paths
                       for parent in Path(path).parents if str(parent) != "."}
        if prefix:
            directories.add(prefix)
        seen, files = set(), set()
        members = []
        for info in archive.infolist():
            member = info.filename
            mode = (info.external_attr >> 16) & 0xFFFF
            if "\\" in member or member.casefold() in seen or not member.startswith(prefix):
                raise ValueError("The ZIP contents do not match the backup inventory")
            seen.add(member.casefold())
            if member in directories and info.is_dir() and stat.S_IFMT(mode) in (0, stat.S_IFDIR):
                continue
            if stat.S_IFMT(mode) not in (0, stat.S_IFREG) or info.is_dir():
                raise ValueError("The ZIP contains a non-file entry")
            name = member.removeprefix(prefix)
            if schema < 3 and name == "BACKUP_INFO.txt":
                continue
            if name not in paths or info.file_size != paths[name]:
                raise ValueError("The ZIP contents do not match the backup inventory")
            destination = catalog.safe_path(root, name)
            if name not in skipped and (wanted is None or name in wanted):
                members.append((info, destination))
            files.add(name)
        if files != paths.keys():
            raise ValueError("The ZIP is missing files")
        if sum(info.file_size for info, _ in members) > shutil.disk_usage(root).free:
            raise ValueError("Not enough disk space to unpack the backup / Мало места для распаковки")
        for info, destination in members:
            destination.parent.mkdir(parents=True, exist_ok=True)
            with archive.open(info) as reader, destination.open("xb") as writer:
                shutil.copyfileobj(reader, writer)
            if wanted is not None and catalog.digest(destination) != hashes[info.filename.removeprefix(prefix)]:
                raise ValueError("Backup changed since inspection / Открой изменённую копию заново")
        yield root


def verify_saved(archive_path, bundle_root):
    manifest = bundle_root / "manifest.json"
    expected = catalog.read_json(manifest)
    with zipfile.ZipFile(archive_path) as saved:
        if len(saved.infolist()) != len(expected["files"]) + 1 or saved.read("manifest.json") != manifest.read_bytes():
            raise ValueError("Backup inventory read-back failed")
        for entry in expected["files"]:
            with saved.open(entry["path"]) as stream:
                if hashlib.file_digest(stream, "sha256").hexdigest() != entry["sha256"]:
                    raise ValueError("Backup read-back failed")


def diagnose(keys, work, allow_newer):
    data = catalog.scan()
    local = {item["key"]: item for item in data["chats"]}
    checks = {key: ("files" if key in local else "missing") for key in keys}
    for app in ("codex", "grok"):
        chats = [local[k] for k in keys if k in local and local[k]["app"] == app and local[k]["complete"]]
        if not chats:
            continue
        try:
            transfer.processes_stopped({app})
        except RuntimeError:
            checks.update({c["key"]: "busy" for c in chats})
            continue
        profile = catalog.roots()
        checks.update({c["key"]: "unavailable" for c in chats})
        try:
            if app == "codex":
                checks.update(ai_native.codex_checks(profile["codex"], profile["codex_sqlite"], work, chats, allow_newer))
            else:
                ai_native.require_version("grok", allow_newer)
                for chat in chats:
                    try:
                        ai_native.verify_grok(profile["grok"], [chat], work, allow_newer)
                        checks[chat["key"]] = "grok_read"
                    except RuntimeError:
                        checks[chat["key"]] = "unreadable"
        except (RuntimeError, OSError, subprocess.TimeoutExpired):
            pass
    return {"conversations": [{"key": k, "check": v} for k, v in checks.items()]}


def inspect_backup(loaded):
    result = inventory(loaded["catalog"])
    result["machine"] = loaded["manifest"].get("machine", "")
    result["created"] = loaded["manifest"].get("created_utc", "")
    result["fingerprint"] = loaded["fingerprint"]
    # Source-level counts in older archives describe the machine, not the selection.
    result["sources"] = []
    for app in catalog.APPS:
        selected = [c for c in result["chats"] if c["app"] == app]
        if selected or any(item["app"] == app for item in result["categories"]):
            result["sources"].append(dict(app=app, state="found", chats=len(selected)))
    for row, chat in zip(result["chats"], loaded["catalog"]["chats"]):
        row["check"], row["messages"] = ai_recovery.check_chat(chat, loaded["root"])
        if row["check"] in {"invalid", "archive"}:
            row["complete"] = False
    return result


def write_zip(bundle_root, destination):
    transfer.assert_outside_profiles(destination, catalog.roots())
    catalog.safe_path(destination.parent, destination.name)
    if destination.exists():
        raise FileExistsError("Choose a new ZIP filename / Выбери новое имя ZIP-файла")
    with tempfile.TemporaryDirectory(prefix=".audion-zip-", dir=destination.parent) as stage:
        temporary = Path(stage) / "backup.zip"
        with zipfile.ZipFile(temporary, "x", compression=zipfile.ZIP_DEFLATED) as archive:
            for path in sorted(bundle_root.rglob("*")):
                if path.is_file():
                    archive.write(path, path.relative_to(bundle_root).as_posix())
        verify_saved(temporary, bundle_root)
        size = temporary.stat().st_size
        if os.name == "nt":
            temporary.rename(destination)  # On Windows rename fails if the destination already exists.
        else:
            os.link(temporary, destination)
    return size


def file_stamp(path):
    if path.is_dir():
        return ""
    info = path.stat()
    return f"{info.st_dev}:{info.st_ino}:{info.st_size}:{info.st_mtime_ns}"


def run(request):
    command = request["command"]
    if command == "inventory":
        return inventory(catalog.scan())
    if command == "library":
        return ai_recovery.library(Path(request["path"]))
    state = Path(request["state"]).absolute()
    state.mkdir(parents=True, exist_ok=True)
    preview = bool(request.get("preview", True))
    job = uuid.UUID(request["job"]).hex
    params = {
        "dry_run": preview,
        "selected_chats": sorted(request.get("chats", [])),
        "data_categories": sorted(request.get("categories", [])),
        "path_map": request.get("mapping", {}),
        "overwrite_conflicts": command == "import" and bool(request.get("overwrite", False)),
        "overwrite_profile": command == "import" and bool(request.get("overwrite_profile", False)),
        "allow_foreign_paths": bool(request.get("allow_saved_paths", False)),
        "allow_newer": bool(request.get("allow_newer", False)),
        "merge_memory": bool(request.get("merge_memory", False)),
        "selected_legacy_only": True,
        "notes_only": bool(request.get("notes_only", False)),
    }
    if not preview and command in {"import", "export"}:
        params["ai_plan_token"] = request["plan_token"]
        if len(params["ai_plan_token"]) != 64:
            raise ValueError("A fresh preview is required / Сначала проверь план")

    def context(work):
        return SimpleNamespace(
            paths=SimpleNamespace(root=work, backup=state / "imports"),
            report_dir=work / "report",
            log=lambda _: None, progress=lambda _: None, cancelled=lambda: False,
        )

    with tempfile.TemporaryDirectory(prefix="audion-transfer-") as directory:
        work = Path(directory)
        if command == "diagnose":
            return diagnose(params["selected_chats"], work, params["allow_newer"])
        if command == "export":
            destination = Path(request["path"]).absolute()
            final = Path(request.get("final_path") or destination).absolute()
            transfer.assert_outside_profiles(final, catalog.roots())
            catalog.safe_path(final.parent, final.name)
            if final.exists() or not final.parent.is_dir():
                raise ValueError("Select an available folder and a new filename")
            params["final_path"] = str(final)
            transfer.assert_outside_profiles(destination, catalog.roots())
            catalog.safe_path(destination.parent, destination.name)
            if destination.suffix.lower() != ".zip" or not destination.parent.is_dir() or destination.exists():
                raise ValueError("Choose a new ZIP filename / Выбери новое имя ZIP-файла")
            # Keep extracted contents and unfinished exports out of synced program folders.
            params["output_path"] = str(work / "exports" / job)
            params["job"] = job
            result = transfer.export_backup(context(work), params)
            if preview:
                size = sum(item["size"] for item in result["entries"])
                if (shutil.disk_usage(work).free < size or shutil.disk_usage(final.parent).free < size
                        or (work.drive.casefold() == destination.drive.casefold() and shutil.disk_usage(work).free < 2 * size)):
                    raise ValueError("Not enough free space / Недостаточно места")
                return {"chats": result["chats"], "files": result["files"], "bytes": size,
                        "plan_token": result["plan_token"]}
            root = Path(result["path"])
            try:
                chats = inspect_backup(transfer.load_bundle(root, selected_legacy_only=True))["chats"]
                checks = [{"key": row["key"], "check": row["check"], "messages": row["messages"]} for row in chats]
                size = write_zip(root, destination)
                return {"verified": all(row["check"] == "readable" for row in checks),
                        "archive_verified": True, "client_checked": False, "conversations": checks,
                        "bytes": size, "chats": result["chats"], "files": result["files"]}
            finally:
                shutil.rmtree(root)
                root.parent.rmdir()
        if command in {"import", "inspect", "view"}:
            original = Path(request.get("final_path") or request["path"])
            stamp = file_stamp(original)
            if request.get("stamp") and stamp != request["stamp"]:
                raise ValueError("Backup changed since inspection / Открой изменённую копию заново")
            selected = None
            if command == "view" and request.get("fingerprint"):
                selected = {"chat": request["chat"], "fingerprint": request["fingerprint"]}
            with bundle(Path(request["path"]), work, selected) as root:
                if command in {"inspect", "view"}:
                    loaded = (dict(selected, root=root) if selected and "catalog" in selected
                              else transfer.load_bundle(root, selected_legacy_only=True))
                    if file_stamp(original) != stamp:
                        raise ValueError("Backup changed during verification")
                    if command == "inspect":
                        return dict(inspect_backup(loaded), stamp=stamp)
                    if request.get("fingerprint") and request["fingerprint"] != loaded["fingerprint"]:
                        raise ValueError("Backup changed since inspection / Открой изменённую копию заново")
                    return ai_recovery.view(loaded, request["chat"], request.get("query", ""), request.get("offset", 0))
                params["expected_fingerprint"] = request.get("fingerprint")
                params["input_path"] = str(root)
                result = transfer.import_backup(context(work), params)
                if preview:
                    plan = state / ("import-plan-" + job + ".json")
                    shutil.copyfile(result["plan_file"], plan)
                    return {"counts": result["counts"], "conversations": result["conversations"], "plan_token": result["plan_token"],
                            "foreign": len(result["foreign_path_files"]) + len(result["foreign_chat_paths"]),
                            "plan": str(plan)}
                return {"counts": result["counts"], "conversations": result["conversations"], "journal": result.get("journal"), "restored": len(result.get("restored_chats", []))}
        if command == "rollback":
            params["journal_path"] = request["path"]
            return {key: value for key, value in transfer.rollback_import(context(work), params).items() if key in {"counts", "status"}}
    raise ValueError(f"Unknown transfer command: {command}")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        result = run(json.loads(sys.stdin.buffer.read()))
        payload = {"result": result}
    except (zipfile.BadZipFile, EOFError, json.JSONDecodeError):
        payload = {"error": "Damaged backup or invalid records / Повреждённая копия или неверный формат записей"}
    except Exception as error:
        payload = {"error": str(error)}
    print("::transfer::" + json.dumps(payload, ensure_ascii=False))


if __name__ == "__main__":
    main()
