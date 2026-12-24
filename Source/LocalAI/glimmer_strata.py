"""Run one explicit Glimmer GGUF with the portable Strata Terminal and its signed CUDA component."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import runpy
import sys
import tempfile

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--install",action="store_true")
    parser.add_argument("--check",action="store_true")
    parser.add_argument("--models",type=Path)
    parser.add_argument("--model")
    parser.add_argument("--context",type=int,default=8192)
    parser.add_argument("--port",type=int,default=8081)
    parser.add_argument("--vision",choices=["off","cpu","gpu"],default="off")
    parser.add_argument("--projector",choices=["q8","bf16"],default="q8")
    parser.add_argument("--draft",action="store_true")
    opt=parser.parse_args()
    terminal=Path(sys.executable).resolve().parent.parent
    if not (terminal/"strata.py").is_file(): raise RuntimeError("Run with Strata Terminal python.exe")
    sys.path.insert(0,str(terminal))
    sys.modules["_wmi"]=None
    from strata_control import shape_engine, engine_component
    if opt.install:
        from strata_cli import update_cmd
        source=update_cmd._feed_source(argparse.Namespace(feed=None),engine_component.components_dir())
        if not shape_engine.ensure("glimmer",source,emit=lambda _:None): raise RuntimeError("Strata component download failed")
    component=shape_engine.find("glimmer",backend="cuda",full=not opt.check)
    if opt.install or opt.check:
        print(json.dumps({"ok":True,"version":str(component.version)}))
        return
    if not opt.models or not opt.models.is_absolute() or opt.models.drive.startswith("\\") or not 1024<=opt.port<=65535 or not 2048<=opt.context<=1048576:
        parser.error("Expected a local model directory, port and context")
    catalog=Path(__file__).resolve().parents[1]/"config/glimmer.json"
    assets={p["id"]:p["artifact"]["asset"] for p in json.loads(catalog.read_text("utf-8-sig"))}
    if not opt.model or not opt.model.startswith("glimmer-gsq-"): parser.error("Invalid model")
    def checked(key):
        item=assets[key]
        path=opt.models/item["file"]
        if path.name!=item["file"] or path.is_symlink() or path.stat().st_size!=item["bytes"]: raise ValueError(key)
        with path.open("rb") as f:
            if hashlib.file_digest(f,"sha256").hexdigest()!=item["sha256"]: raise ValueError("SHA-256 "+key)
        return str(path)
    model=checked(opt.model)
    args=["--model",model,"--ctx",str(opt.context),"--parallel","1","--kv","q8_0" if opt.context>8192 else "auto"]
    tok=opt.models/"Strata"/"packs"/opt.model/"tokenizer"
    work=Path(__file__).resolve().parents[2]/"._runtime"/"glimmer"
    work.mkdir(parents=True,exist_ok=True)
    cfg=dict(exe="component:strata-glimmer",args=args,cwd=str(terminal),tokenizer=str(tok),
             model_name=opt.model,arch="muse-glimmer",log=str(work/f"{opt.model}-{opt.port}.log"),
             lib_dirs=[],port=opt.port,drafting="off",family="glimmer",gpu=0,host="127.0.0.1")
    if opt.draft:
        cfg["glimmer_draft"]=checked("draft")
        args.extend(["--draft",cfg["glimmer_draft"]])
    if opt.vision!="off":
        cfg.update(glimmer_mmproj=checked(opt.projector),glimmer_vision_device=opt.vision)
        args.extend(["--mmproj",cfg["glimmer_mmproj"],"--vision-mode",opt.vision])
    if not all((tok/name).is_file() for name in ("tokenizer.json","vocab.json","merges.txt","chat_template.jinja")):
        import subprocess
        tok.mkdir(exist_ok=True,parents=True)
        if not tok.resolve().is_relative_to(opt.models.resolve()): raise ValueError("Tokenizer folder")
        subprocess.run([component.exe,"--export-tokenizer",model,tok],cwd=component.exe.parent,check=True,
                       stdout=subprocess.DEVNULL,timeout=120,creationflags=subprocess.CREATE_NO_WINDOW)
    # A model folder may contain other weights and projectors. Never ask launch/adopt to pick the first one.
    with tempfile.NamedTemporaryFile(mode="w",dir=work,suffix=".json",encoding="utf-8",delete=False) as f:
        json.dump(cfg,f)
    sys.argv=[str(terminal/"strata.py"),"serve","--offline","--profile",f.name,
              "--host","127.0.0.1","--port",str(opt.port),"--parallel","1"]
    runpy.run_path(sys.argv[0],run_name="__main__")

if __name__=="__main__":
    main()
