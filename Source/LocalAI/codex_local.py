"""One local task on the current Codex host. Python 3.12+, Windows, NVIDIA."""
import argparse, base64, csv, ctypes, http.client, json, os, secrets, shutil, socket, subprocess as sp, sys, time
from contextlib import contextmanager
from pathlib import Path

MANAGER = Path(__file__).resolve().parents[2]
HOST = socket.gethostname()
LOCAL = "127.0.0.1"
PROFILES = {
    "inkling": ("Basalt/Inkling-2-Mini-NVFP4-MX8.basalt", 16384, 2048),
    "qwen": ("Basalt/Qwen4-35B-A3B-NVFP4.basalt", 16384, 2048),
    "inkling-vision": ("Basalt/Inkling-2-Mini-NVFP4-MX8.basalt", 16384, 2048),
    "qwen-vision": ("Basalt/Qwen4-35B-A3B-NVFP4.basalt", 16384, 2048),
    "llama-inkling-vision": ("Inkling-2-Mini-GSQ-RCO-IQ3_S.gguf", 16384, 2048),
    "gemma": ("Basalt/Gemma-4-26B-A4B-it-NVFP4-F8.basalt", 65536, 8192),
    "gemma-vision": ("Basalt/Gemma-4-26B-A4B-it-NVFP4-F8.basalt", 16384, 1536),
    "llama-gemma": ("llama.cpp/gemma-4-26B-A4B-it-qat-UD-Q4_K_XL.gguf", 16384, 8192),
    "llama-vision": ("llama.cpp/gemma-4-26B-A4B-it-qat-UD-Q4_K_XL.gguf", 16384, 1536),
}
GLIMMER = {p["id"]:p["artifact"]["asset"] for p in json.loads(
    (Path(__file__).resolve().parents[1]/"config/glimmer.json").read_text("utf-8-sig"))}
for _id,_asset in GLIMMER.items():
    if _id.startswith("glimmer-"):
        PROFILES[_id]=(_asset["file"],32768,4096)
        PROFILES[_id+"-vision"]=(_asset["file"],32768,4096)
SYSTEM = Path(os.environ["SystemRoot"]) / "System32"

@contextmanager
def reserve(gpu):
    # One runner per GPU in this Windows logon session, independent of drive and profile path.
    kernel=ctypes.WinDLL("kernel32", use_last_error=True)
    create=kernel.CreateMutexW
    create.argtypes=(ctypes.c_void_p,ctypes.c_int,ctypes.c_wchar_p)
    create.restype=ctypes.c_void_p
    kernel.CloseHandle.argtypes=(ctypes.c_void_p,)
    ctypes.set_last_error(0)
    handle=create(None,False,"Local\\AudionCodexLocal-"+gpu["uuid"])
    if not handle: raise ctypes.WinError(ctypes.get_last_error())
    try:
        if ctypes.get_last_error()==183: raise RuntimeError("This GPU already has a codex_local task")
        yield
    finally:
        kernel.CloseHandle(handle)

def select_card(cards, index):
    if index is None: return cards[0] if len(cards)==1 else None
    return next((x for x in cards if x["index"]==index),None)

def inventory():
    query = "index,name,compute_cap,memory.total,memory.used,temperature.gpu,uuid"
    try:
        out = sp.check_output([SYSTEM/"nvidia-smi.exe", "--query-gpu="+query,
            "--format=csv,noheader,nounits"], text=True, timeout=12, stderr=sp.DEVNULL)
    except (OSError, sp.SubprocessError):
        return []
    return [dict(index=int(i), name=n, compute=cc, totalMiB=int(t), usedMiB=int(u),
                 temperatureC=temp, uuid=uid)
            for i,n,cc,t,u,temp,uid in csv.reader(out.splitlines(), skipinitialspace=True)]

def setup(manager, models, profile, gpu):
    model,ctx,limit = PROFILES[profile]
    model = models / model
    vision = profile.endswith("-vision")
    llama = manager / "Portable" / "llama.cpp"
    missing = []
    if not model.is_file(): missing.append(str(model))
    name=profile.removesuffix("-vision")
    if name.startswith("glimmer-gsq-"):
        folder=manager/"Portable"/"Strata Terminal"
        exe=folder/"python"/"python.exe"
        helper=Path(__file__).resolve().with_name("glimmer_strata.py")
        if not helper.is_file(): missing.append(str(helper))
        comp=Path(os.environ.get("STRATA_COMPONENTS_DIR",Path(os.environ["LOCALAPPDATA"])/"Strata/components"))
        if not any((comp/"shapes/glimmer/engine").glob("*-windows-x86_64-cuda-*/strata-glimmer.exe")):
            missing.append("Strata Glimmer CUDA")
        if vision and not (models/GLIMMER["q8"]["file"]).is_file(): missing.append(GLIMMER["q8"]["file"])
        runtime="Strata · Glimmer"
        extra=[folder/"python"]
        args=["-I","-B","-X","utf8",helper,"--models",models,"--model",name,"--context",ctx,
              "--vision","cpu" if vision else "off"]
    elif profile.startswith("llama-"):
        exe = llama / "llama-server.exe"
        if not exe.is_file():
            installed = shutil.which("llama-server.exe")
            if installed:
                exe = Path(installed).resolve()
                llama = exe.parent
        draft = model.with_name("mtp-gemma-4-26B-A4B-it-Q8_0.gguf")
        args = ["--offline","--no-webui","--no-ui-mcp-proxy","--model",model,
                "--ctx-size",ctx,"--parallel",1,"--jinja","--fit","on","--fit-target",1500,
                "--cache-type-k","q8_0","--cache-type-v","q8_0","--flash-attn","on"]
        if draft.is_file() and profile != "llama-inkling-vision":
            args += ["--spec-type","draft-mtp","--model-draft",draft]
        if profile == "llama-inkling-vision":
            proj = models / "llama.cpp" / "mmproj-Inkling-2-Mini-BF16.gguf"
            args += ["--mmproj",proj,"-ub",2048,"-b",2048]
            if not proj.is_file(): missing.append(str(proj))
        elif vision:
            proj = model.with_name("mmproj-F16.gguf")
            args += ["--reasoning","off","--mmproj",proj,"--image-max-tokens",1120,"-ub",1152,"-b",2048]
            if not proj.is_file(): missing.append(str(proj))
        else:
            args += ["--reasoning","on","--reasoning-budget",6144,"--reasoning-format","deepseek"]
        extra = [llama]
        runtime = "llama.cpp"
    else:
        folder = manager / "Portable" / "Basalt"
        envdir,cuda = folder/".venv", folder/"cuda-13.0.2"
        runtime = "Basalt · Portable"
        exe = folder / "bin/basalt.exe"
        extra = [envdir/"Scripts",cuda]
        for file in [extra[0]/"python.exe",cuda/"cudart64_13.dll",cuda/"cublas64_13.dll",cuda/"cublasLt64_13.dll"]:
            if not file.is_file(): missing.append(str(file))
        if not gpu or gpu["compute"]!="12.0": missing.append("Windows Basalt requires SM 12.0")
        args = ["serve","--gpu",0,"--model",model,"--max-context",ctx,"--kv",
                "fp8" if profile.startswith("gemma") else "int8"]
        if name.startswith("glimmer-"):
            args+=["--max-running",1,"--spec",0,"--vram-reserve-mib",512]
        if vision: args += ["--vision","dynamic"]
    if not exe.is_file(): missing.append(str(exe))
    if not gpu: missing.append("Select a detected NVIDIA GPU")
    info = dict(profile=profile, runtime=runtime, context=ctx, maxOutput=limit,
                filesAndDeviceOK=not missing, issues=missing)
    return info, list(map(str,[exe,*args])), extra

class StagingError(RuntimeError):
    pass

def api(port, route, data=None, timeout=4):
    conn = http.client.HTTPConnection(LOCAL,port,timeout=timeout)
    try:
        conn.request("GET" if data is None else "POST", "/v1/"+route,
                     None if data is None else json.dumps(data).encode(), {"Content-Type":"application/json"})
        res=conn.getresponse()
        if res.status!=200:
            if res.status == 500 and b"prompt's staging holds" in res.read(2048):
                raise StagingError("Basalt: insufficient GPU staging capacity for experts")
            raise RuntimeError(f"Local API HTTP {res.status}")
        return json.loads(res.read())
    finally:
        conn.close()

def request(profile, prompt, image):
    if not prompt.strip(): raise ValueError("An explicit UTF-8 prompt on stdin is required")
    vision=profile.endswith("-vision")
    if vision != bool(image): raise ValueError("Only Vision profiles require one local PNG or JPEG")
    content=prompt
    if vision:
        if str(image).startswith(("\\\\","//")) or not image.is_file() or image.stat().st_size>16*1024**2:
            raise ValueError("Use a local image up to 16 MiB")
        data=image.read_bytes()
        if data.startswith(b"\x89PNG\r\n\x1a\n"): mime="image/png"
        elif data.startswith(b"\xff\xd8\xff"): mime="image/jpeg"
        else: raise ValueError("Expected PNG or JPEG")
        content=[dict(type="image_url",image_url=dict(url="data:"+mime+";base64,"+base64.b64encode(data).decode())),
                 dict(type="text",text=prompt)]
    body=dict(messages=[dict(role="user",content=content)],temperature=0,stream=False,max_tokens=PROFILES[profile][2])
    if profile.startswith("glimmer-"): body["reasoning_effort"]="medium"
    if profile=="gemma-vision": body["reasoning_effort"]="none"
    return body

def guard_worker():
    # This one-shot worker is the sole owner of a non-inheritable Windows Job handle.
    # If the MCP client cancels or kills it, Windows also reaps the engine and its children.
    from ctypes import wintypes as w
    class Limits(ctypes.Structure):
        _fields_ = [("times", ctypes.c_int64*2), ("flags", w.DWORD),
                    ("minimum", ctypes.c_size_t), ("maximum", ctypes.c_size_t),
                    ("active", w.DWORD), ("affinity", ctypes.c_size_t),
                    ("priority", w.DWORD), ("scheduling", w.DWORD)]
    class Extended(ctypes.Structure):
        _fields_ = [("limits", Limits), ("io", ctypes.c_uint64*6), ("memory", ctypes.c_size_t*4)]
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateJobObjectW.restype = w.HANDLE
    kernel.SetInformationJobObject.argtypes = [w.HANDLE, ctypes.c_int, ctypes.c_void_p, w.DWORD]
    kernel.AssignProcessToJobObject.argtypes = [w.HANDLE, w.HANDLE]
    config = Extended()
    config.limits.flags = 0x2000  # JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
    job = kernel.CreateJobObjectW(None, None)
    if not job or not kernel.SetInformationJobObject(job, 9, ctypes.byref(config), ctypes.sizeof(config)) or \
            not kernel.AssignProcessToJobObject(job, w.HANDLE(-1)):
        raise ctypes.WinError(ctypes.get_last_error())
    # Keep this handle open until process exit, including on an unhandled exception.

@contextmanager
def engine(plan, gpu, requested_port=0):
    info,cmd,extra=plan
    if info["issues"]: raise RuntimeError(" | ".join(info["issues"]))
    with socket.socket() as sock:
        sock.bind((LOCAL,requested_port))
        port=sock.getsockname()[1]
    strata=info["profile"].startswith("glimmer-gsq-")
    alias=info["profile"].removesuffix("-vision") if strata else "audion-"+secrets.token_hex(12)
    if not strata: cmd+=["--alias",alias,"--host",LOCAL]
    cmd+=["--port",str(port)]
    env={k:os.environ[k] for k in ("SYSTEMROOT","WINDIR","COMSPEC","PROGRAMFILES","PROGRAMDATA",
         "SYSTEMDRIVE","NUMBER_OF_PROCESSORS","PROCESSOR_ARCHITECTURE","USERNAME","COMPUTERNAME","TEMP","TMP") if k in os.environ}
    home=Path(os.environ["LOCALAPPDATA"])/"Audion"/"CodexLocal"
    home.mkdir(exist_ok=True,parents=True)
    env.update(HOME=str(home),USERPROFILE=str(home),LOCALAPPDATA=str(home),APPDATA=str(home),
               PATH=os.pathsep.join(map(str,[*extra,SYSTEM,SYSTEM.parent])),
               PYTHONUTF8="1",PYTHONDONTWRITEBYTECODE="1",CUDA_VISIBLE_DEVICES=gpu["uuid"])
    if cmd[1]=="serve": env["VIRTUAL_ENV"]=str(extra[0].parent)
    if strata:
        env.update(STRATA_COMPONENTS_DIR=os.environ.get("STRATA_COMPONENTS_DIR",str(Path(os.environ["LOCALAPPDATA"])/"Strata/components")),
                   STRATA_NO_AUTO_UPDATE="1")
    start=time.monotonic()
    proc=sp.Popen(cmd,cwd=home,env=env,stdin=sp.DEVNULL,stdout=sp.DEVNULL,stderr=sp.DEVNULL,
                  creationflags=sp.CREATE_NO_WINDOW)
    try:
        while time.monotonic()-start<300:
            if proc.poll() is not None: raise RuntimeError(f"Engine exited with code {proc.returncode}")
            try: catalog=api(port,"models")
            except (OSError,http.client.HTTPException,RuntimeError):
                time.sleep(1)
                continue
            if alias not in [m.get("id") for m in catalog.get("data",[])]: raise RuntimeError("Unexpected server")
            break
        else: raise TimeoutError("Model did not become ready")
        yield port, alias
    finally:
        if proc.poll() is None:
            sp.run([SYSTEM/"taskkill.exe","/PID",str(proc.pid),"/T","/F"],capture_output=True,timeout=20,
                   creationflags=sp.CREATE_NO_WINDOW)
            proc.wait(timeout=10)

def complete(port, alias, body):
    result=api(port,"chat/completions",dict(body,model=alias),timeout=600)
    choice=result["choices"][0]
    if choice.get("finish_reason")!="stop": raise RuntimeError("Incomplete model response")
    answer=choice["message"].get("content")
    if not isinstance(answer,str) or not answer.strip(): raise RuntimeError("Empty result")
    return answer

def execute(plan, gpu, body):
    info=plan[0]
    start=time.monotonic()
    with engine(plan,gpu) as (port,alias):
        answer=complete(port,alias,body)
        return dict(host=HOST,gpu=gpu["name"],profile=info["profile"],context=info["context"],
                    seconds=round(time.monotonic()-start,2),answer=answer)

def terminal(plan, gpu, opt):
    # No Codex client, agent tools, project scanning or history file.
    print(f"{HOST} · {opt.profile} · {gpu['name']} · loading...", flush=True)
    with engine(plan,gpu,opt.port) as (port,alias):
        print(f"Base URL: http://{LOCAL}:{port}/v1\nModel: {alias}\nContext: {plan[0]['context']}", flush=True)
        if opt.action == "serve":
            print("Local API ready. Press Enter to stop.", flush=True)
            sys.stdin.readline()
            return
        history=[]
        print("Local chat. /reset clears history. /exit stops the model.", flush=True)
        while True:
            try: prompt=input("> ").strip()
            except EOFError: break
            if prompt=="/exit": break
            if prompt=="/reset":
                history.clear()
                continue
            if not prompt: continue
            image=opt.image
            if opt.profile.endswith("-vision") and not image:
                try: image=Path(input("PNG / JPEG: ").strip().strip('"'))
                except EOFError: break
            body=request(opt.profile,prompt,image)
            body["messages"]=history+body["messages"]
            answer=complete(port,alias,body)
            # Keep images out of later turns. Print as plain text, never terminal control codes.
            if not image: history=body["messages"]+[dict(role="assistant",content=answer)]
            print("".join(c for c in answer if c.isprintable() or c in "\n\t"),flush=True)

def status(manager, models, index):
    cards = inventory()
    gpu = select_card(cards, index)
    return dict(host=HOST,models=str(models),gpu=[{k:v for k,v in c.items() if k!="uuid"} for c in cards],
                selected=gpu["index"] if gpu else None, profiles=[setup(manager,models,p,gpu)[0] for p in PROFILES])

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action",choices=("status","ask","chat","serve","benchmark"),nargs="?",default="status")
    parser.add_argument("--port",type=int,default=0,help="Local IDE API only. Default: free port")
    parser.add_argument("--host",help="Expected Windows computer name, required for ask")
    parser.add_argument("--gpu",type=int)
    parser.add_argument("--context",type=int,choices=(8192,16384,32768,65536,131072))
    parser.add_argument("--suite",choices=("quick","practical","extended"),default="quick")
    parser.add_argument("--limit",type=int,choices=(1024,2048,4096,8192,16384,32768),default=None)
    parser.add_argument("--effort",choices=("auto","low","medium","high","xhigh"))
    parser.add_argument("--retry",action="store_true")
    parser.add_argument("--draft",choices=("off","on"),default="off")
    parser.add_argument("--manager",type=Path,default=MANAGER)
    parser.add_argument("--models",type=Path,required=True)
    parser.add_argument("--profile",choices=list(PROFILES))
    parser.add_argument("--image",type=Path)
    opt=parser.parse_args()
    if opt.port and (opt.action!="serve" or not 1024<=opt.port<=65535): parser.error("Invalid local API port")
    if opt.host and opt.host.casefold()!=HOST.casefold(): raise ValueError(f"Wrong host. Current machine is {HOST}")
    manager, models = opt.manager.resolve(), opt.models.resolve()
    if opt.action=="status":
        return status(manager, models, opt.gpu)
    gpu=select_card(inventory(),opt.gpu)
    if not opt.host or not opt.profile or not gpu: raise ValueError("Specify --host, --profile and select --gpu if needed")
    if opt.action=="benchmark":
        guard_worker()
        name=opt.profile.removesuffix("-vision")
        model={"inkling":"inkling-basalt","gemma":"gemma-basalt","qwen":"qwen4-basalt",
               "llama-inkling":"inkling-local","llama-gemma":"gemma-local","llama":"gemma-local"}.get(name,name)
        cmd=[manager/"App/AudionSystemManager.exe","--workspace","local-benchmark",model,models,
             gpu["uuid"],str(opt.context or PROFILES[opt.profile][1]),"on" if opt.profile.endswith("-vision") else "off",
             opt.suite,str(opt.limit or 0),opt.effort or ("medium" if name.startswith("glimmer-") else "auto"),
             "retry" if opt.retry else "once"]
        if opt.draft=="on": cmd.append("--draft")
        report=sp.run(cmd,capture_output=True,timeout=1190,creationflags=sp.CREATE_NO_WINDOW,
                      env={**os.environ,"AUDION_SYSTEM_ROOT":str(manager)})
        result=json.loads(report.stdout)
        if report.returncode: raise RuntimeError(result.get("error","Benchmark failed"))
        return dict(host=HOST,benchmark=result)
    if opt.limit or opt.effort or opt.retry or opt.suite!="quick": raise ValueError("Benchmark options only")
    if opt.context or opt.draft=="on":
        if not opt.profile.startswith("glimmer-"): raise ValueError("Only Glimmer accepts context and draft overrides")
        f,c,l=PROFILES[opt.profile]
        PROFILES[opt.profile]=(f,opt.context or c,l)
    plan=setup(manager,models,opt.profile,gpu)
    if opt.draft=="on":
        if opt.profile.startswith("glimmer-gsq-"): plan[1].append("--draft")
        else: plan[1][plan[1].index("--spec")+1]="16"
    if opt.action in ("chat","serve"):
        guard_worker()
        with reserve(gpu):
            terminal(plan,gpu,opt)
        return dict(host=HOST,stopped=True)
    prompt=sys.stdin.buffer.read().decode("utf-8-sig")
    body=request(opt.profile,prompt,opt.image)
    guard_worker()
    with reserve(gpu):
        start=time.monotonic()
        try:
            return execute(plan,gpu,body)
        except StagingError:
            # Only retry this specific prefill failure, never a partial answer or a long prompt.
            if opt.profile!="gemma" or len(prompt.encode("utf-8"))>6000: raise
            info, cmd, _ = plan
            info["context"]=16384
            cmd[cmd.index("--max-context")+1]="16384"
            result=execute(plan,gpu,body)
            result.update(fallback="64K to 16K: Basalt expert staging",seconds=round(time.monotonic()-start,2))
            return result

if __name__=="__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try: print(json.dumps(main(),ensure_ascii=False,indent=2))
    except KeyboardInterrupt:
        sys.exit(130)
    except Exception as exc:
        print(json.dumps(dict(host=HOST,error=str(exc)),ensure_ascii=False))
        sys.exit(1)
