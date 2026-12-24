# Local agent from scratch or from a portable kit

**Contents**

- [Application and model locations](#application-and-model-locations)
- [1. Start here](#1-start-here)
- [2. Choose a model by available memory](#2-choose-a-model-by-available-memory)
- [3. First chat and Vision check](#3-first-chat-and-vision-check)
- [4. Troubleshooting](#4-troubleshooting)
- [5. Reproducible Codex session](#5-reproducible-codex-session)
- [6. Review RU/EN output](#6-review-ruen-output)

## Application and model locations

Keep one application folder for daily use. The model directory can live elsewhere. Replace the example drive letter with your data drive.

| Item | Example | Purpose |
|---|---|---|
| Dev Manager | `S:\TOOLS\Audion Dev Manager\Start.exe` | Starts the application. This folder contains App, Portable and settings. |
| Models | `S:\AI\Models` | Select this parent directory. Keep weights, Vision projectors, adapters and engine subdirectories together. |
| Strata components | `S:\AI\Strata-components` | Optional CUDA components already stored on the data drive. |
| Clients | `S:\AI\Models\Clients` | Pi profiles and launchers for local IDEs. Web works without them. |

1. Extract the full build once to a permanent directory or open the existing copy. Install a GPU driver on a new PC. The packaged application runs without an SDK.
2. In **Local AI → Servers → Model folder**, choose `S:\AI\Models` and click **Save on this PC**. Use a directory on a fixed local non-system volume outside the application. Avoid links, network paths, drive roots, individual GGUF files and the Basalt subfolder.
3. Open **Scenarios → Local agent**. Confirm the GPU, folder, model and Vision setting. Select **Engine only · no IDE**. Check the plan before preparing. Expect zero download bytes for existing weights. If gigabytes appear, check the selected variant, file names, revision, layout and optional assets.
4. In **Servers**, start the model. **Web** opens the Strata or llama.cpp interface. Basalt opens its dashboard. Enable **Dev Manager chat** before starting if you want the optional built-in chat and its generation settings.

**Already set up?** Open **Local AI → Installed → Check versions**. Review available IDE and engine updates, their sources and uninstall options. Retry unknown versions. Check VS Code on its own page and model revisions separately. Stop the affected program and check the target version before updating.

**Choosing a client.** The default installs the engine and selected files. For terminal tasks choose **Pi CLI**, start the model and run the profile’s pi.cmd from your project directory. **BB · Pi** prepares a profile and launcher while keeping your plugins and global settings. Enable Pi in BB if needed and check any existing cloud features. Only **BB · Pi + Memory** opens BB during setup, enables Memory and third-party Memory Explorer with your user privileges, and disables AI titles, commit messages and voice across BB. Configure BB Connect separately in BB.

**After reinstalling Windows**, keep the existing application and data directories. Select the directory again if the path or computer name changed. A saved path for this host takes priority. Check the driver, engine dependencies and Python 3.12 for Basalt. A Python environment may refer to a previous system installation. Recreate IDE profiles and MCP registration as needed. Reuse verified weights when repairing the engine.

**To transfer one folder**, optionally build a portable kit. It contains a separate application with selected engines and weights. In a finished kit, run `Verify.cmd` followed by `Dev Manager.cmd`. A normal data directory may have neither file.

### What BB Local does

Web chat only requires the model server. For project work BB runs Pi, which sends requests to the model through the local API. **BB Local** starts your installed BB with Pi. The command file sets the path to Pi for that process and selects a profile under `Clients` in the model directory. Keep a single installation of BB.

On a new Windows system, check the GPU driver, network access and WinGet for system dependencies. A folder named AI is optional. Saving a path such as `D:\Data\Weights` creates the directory. The plan can include the engine, Node.js LTS, Git, Pi and BB.

After a BB update, quit BB fully and test a short prompt and an image. If Web still works, keep the weights and check the Pi path, profile, port and BB plugins. A change to the BB CLI can require a Dev Manager update. Rebuilding a profile will not recover chat history.

The 2.29.0 wizard offers standalone OpenCode and Orca with OpenCode. It does not configure BB with OpenCode.

**RTX with 12 GB or more.** In Scenarios → Local agent, choose a GPU, a local Models directory and Engine only. Review the recommendation and download size. On a 12 GB Blackwell SM 12.0 card start with Basalt STQ 2.00. For other 12 GB RTX cards try Strata IQ2_XS with the Q8_0 Vision projector on CPU. Keep 32K context, Vision enabled and DFlash 2 off on 12 GB. Select Prepare, then Local AI → Servers → Start. If allocation fails, stop other workloads or switch to Strata. Larger cards have additional choices. A saved profile takes precedence.

Run **Benchmark** on the active server and save the report. Quick warms up once and scores three synthetic text documents, including missing and extra IDs, first token latency, speed and sampled GPU memory. Run Extended with Vision enabled for the built-in image check. Export the session with XLSX before closing. Save the Glimmer launch profile separately for reuse on this machine. In Dev Manager chat, 32K with an 8K output allowance leaves up to 24K for the entire input, including history, tools and images. For short tasks try 1–2K output first and check for truncation.

Start with one model on one computer. Choose Pi or BB with Pi for project work. This route needs neither a cloud model account nor MCP registration. Replace E:\AI throughout with the actual location.

## 1. Start here

**Moving data to another PC.** Keep one Dev Manager installation in TOOLS on each PC. Transfer Models and the optional Strata-components under AI. Start the application from TOOLS and select the local Models directory. Data-only transfers require no KIT.sha256, extra launcher or application copy. Choose the full portable kit only when a separate application is explicitly required.

**Inkling Vision on Strata.** In Scenarios → Local agent, choose Strata → Inkling 2 Mini IQ3_S, enable Vision, select the native engine and point to Models. Start at 32K or try 16K if memory is tight. Review the download size, prepare the profile and start the server. Web opens Strata's chat. The GGUF is shared with llama.cpp. The wizard checks Strata's Vision v2 reader and two tokenizer files. SQ-10 remains text-only in the wizard.

**Full export including the app only.** Copy the entire AI directory to a local data drive. E:\AI should contain Verify.cmd, Dev Manager.cmd, KIT.sha256, Models and Audion Dev Manager side by side. Strata also needs Strata-components. Run Verify.cmd before updating anything. Wait for **SHA-256 OK**. This may take several minutes. Then run Dev Manager.cmd. Shortcuts from the original PC may contain obsolete paths.

**Application only.** Run Start.exe and open **Scenarios → Local agent**. Choose the Models directory, GPU, one model and a client. Review download size and installations. **Prepare** retrieves missing files and checks weights. To move to another computer, use the portable kit scenario with a destination that does not exist yet. The kit contains the models and engines selected at build time. Read README.md for its inventory.

**Before starting** run `nvidia-smi`. If the card is missing, check the driver. The verified CUDA 13 q4_lite component requires driver 580.65 or later. RTX branding alone does not establish compatibility. Stop other inference servers and release VRAM. A first run on a new PC can require network access, IDE dependencies and auxiliary Strata files.

## 2. Choose a model by available memory

In **Scenarios → Local agent**, check the RTX and the folder **E:\AI\Models**. **RTX 20–40** suggests a profile using files already present. The button downloads nothing. These are conservative starting thresholds. Manual selection is available.

| Profile | RAM total / available | VRAM total / free | Context |
|---|---|---|---|
| Glimmer 1.5 | 16 / 10 GiB | 11,500 / 4,096 MiB | 32K |
| Qwen4 35B A3B, Strata | 60 / 42 GiB | 11,500 / 9,500 MiB | 64K |
| Inkling 2 Mini, llama.cpp | 24 / 14 GiB | 5,800 / 4,096 MiB | 16K |

If no profile fits, review the files and available memory. Try 16K or 8K and a lighter model manually. Reducing context does not shrink the weights. Compatible SM 12.0 GPUs can also run Basalt if included.

### Optional Qwen4 files

Strata Qwen4 uses three paths relative to Models. Text needs the first two.

- `Qwen4-35B-A3B-GSQ-RCO-IQ3_XXS-00001-of-00002.gguf` holds the 15.54 GB main weights.
- `ngram\Qwen4-35B-A3B-ngram-Q8_0.gguf` holds the 21.76 GB PLE table. Keep its original name and location.
- `mmproj-BF16.gguf` is the 0.90 GB Vision projector for reading images. Image generation is separate.

Allow roughly 20 GiB plus a margin for first-run preparation in Models\Strata. On a clean RTX 5070 test the checksum took 27 seconds, planning about 6 seconds and preparation plus startup 108 seconds. Wait for readiness before opening another instance. Start with **PLE Auto**. If RAM is scarce, open **Generation**, select **PLE from SSD** and restart the server. This requests disabling automatic table placement in RAM. OS caching can still occur. DFlash starts off. 

## 3. First chat and Vision check

1. Choose one starting model, **Engine only · no IDE** or **BB · Pi**, context and port 8081. Enable Vision for the image test. Expect **0 bytes** of new weights for a complete kit. If the plan lists gigabytes, check the path, selected models and options before approval.
2. Review dependencies and click **Prepare**. Close BB before setting up either BB profile. The plan lists required components. Use the profile prepared on this computer under `Models\Clients`.
3. Click **Servers**, check the GPU, model, context, Vision and port, then **Start**. Wait for readiness. If you prepared BB, run **BB Local.cmd** and select Pi and the active model.
4. Ask for the exact reply “OK”. Attach a small image with a known number and amount without revealing the answer. Compare digits, punctuation and spaces. In another PowerShell window check the model and Vision capability of the running Strata instance. Substitute your port if needed.

~~~powershell
(Invoke-RestMethod http://127.0.0.1:8081/v1/models).data.id
(Invoke-RestMethod http://127.0.0.1:8081/props).modalities.vision
~~~

Expect `qwen4-35b-a3b-gsq-rco-iq3_xxs` and `True`. Other engines may expose different properties. Click **Stop** before switching. Keep the server on 127.0.0.1. IDEs, plug-ins and agent tools can access the network independently.

## 4. Troubleshooting

- **SHA-256 failure.** Check before the first run. Compare the affected path with the source and recopy only the damaged file. Updates can change the original checksums.
- **spawn pi ENOENT.** Close all BB windows, prepare BB on this computer and start BB Local.cmd. Keep other installations of Pi out of the system PATH. Recreate the profile after changing the drive, model or port.
- **Text works but images fail.** Check mmproj, q4_lite Vision, /props and a new Pi chat. The qwen-q8 workspace preset is for text. Select Local agent for Vision.
- **Port occupied.** Stop your previous instance or change both the profile and server port. Leave unknown processes alone. Do not start Qwen4.cmd alongside the panel.
- **Strata CLI only.** In a Qwen4 kit run `.\Qwen4.cmd plan` to inspect it. `.\Qwen4.cmd` launches a separate 64K preset after confirmation. `.\Qwen4.cmd stop` stops that preset. Use Dev Manager for GPU choice, smaller contexts and verified weights.

## 5. Reproducible Codex session

### Regular installation without a kit

In a fresh PowerShell 7 window set both paths, the GPU index from `nvidia-smi` and the client (`native` or `bb-pi`). This example requires a compatible RTX with Vision. Use `agent-catalog` to inspect variants. The location from `inventory` is a suggestion. The CLI uses the request path without saving a GUI preference. The first block only writes the request file and previews the plan.

~~~powershell
$manager = 'S:\TOOLS\Audion Dev Manager'
$models = 'S:\AI\Models'
$gpuIndex = 0
$client = 'native'
$env:AUDION_SYSTEM_ROOT = $manager
$exe = Join-Path $manager 'App\AudionSystemManager.exe'
$components = Join-Path (Split-Path -Parent $models) 'Strata-components'
if (Test-Path -LiteralPath $components) { $env:STRATA_COMPONENTS_DIR = $components }
$info = & $exe --workspace agent-recommend vision | Out-String | ConvertFrom-Json
$card = @($info.devices | Where-Object { $_.device.index -eq $gpuIndex })
if ($LASTEXITCODE -ne 0 -or $card.Count -ne 1 -or !$card[0].recommendation.model) { throw 'Check GPU and model' }
$rec = $card[0].recommendation
$req = @{model=$rec.model; device=$card[0].device.id; folder=$models; client=$client
         context=$rec.context; vision=$true; dFlash=$false; port=8081}
$file = Join-Path $env:TEMP "local-agent-$([guid]::NewGuid()).json"
$req | ConvertTo-Json | Set-Content -LiteralPath $file -Encoding utf8
$plan = & $exe --workspace agent-plan $file | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$plan.hash) { throw 'Check plan' }
$req | Select-Object model,folder,client,context,port | Format-List
$plan | Select-Object downloadBytes,install,clientFolder,hash | Format-List
~~~

Review model, port, installs and download size. Zero bytes applies only to model assets. After approval, prepare in the same window. Stop and review any changed plan.

~~~powershell
& $exe --workspace agent-prepare $file $plan.hash | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Preparation failed' }
$plan = & $exe --workspace agent-plan $file | Out-String | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$plan.hash -or $plan.downloadBytes -ne 0 -or $plan.install.Count) { throw 'Review plan' }
& $exe --workspace agent-serve $file $plan.hash | Out-Host
~~~

Keep the console open. Check `/v1/models` from another window. Use `bb.launcher` from the plan for BB. Enter STOP to end the server.

### Exported kit with KIT.sha256 only

Read START.md and the SKILL.md inside Audion Dev Manager. Start in the verified kit root. Never reuse another PC’s GPU UUID. For multiple RTX cards append the GPU index after native. Replace native with bb-pi for BB without plugin changes. Preview first.

~~~powershell
Set-Location 'E:\AI'
$env:AUDION_SYSTEM_ROOT = Join-Path $PWD 'Audion Dev Manager'
$env:STRATA_COMPONENTS_DIR = Join-Path $PWD 'Strata-components'
$exe = Join-Path $env:AUDION_SYSTEM_ROOT 'App\AudionSystemManager.exe'
$file = Join-Path $env:TEMP "local-agent-$PID.json"
$req = & $exe --workspace kit-profile native | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$req.model) { throw 'Check GPU / Models' }
$req | ConvertTo-Json -Depth 6 | Set-Content $file -Encoding utf8
$plan = & $exe --workspace agent-plan $file | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$plan.hash) { throw 'Check profile' }
$plan | Select-Object downloadBytes,install,clientFolder,hash
$req | Select-Object model,folder,port,vision,context
~~~

Confirm the model, folder, port and install list with the owner. Zero bytes refers to model assets. Clients can require internet access. Once approved, use the same shell for the next block. Preparation changes the plan, so retrieve its new hash.

~~~powershell
if (!$plan.hash -or $plan.downloadBytes -ne 0) { throw 'Check model files' }
& $exe --workspace agent-prepare $file $plan.hash | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Preparation failed' }
$plan = & $exe --workspace agent-plan $file | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$plan.hash) { throw 'Review plan' }
& $exe --workspace agent-serve $file $plan.hash | Out-Host
~~~

Keep the console open. Probe the API from a second shell. Start BB Local.cmd for BB. Enter **STOP** followed by Enter in the first shell to stop. agent-serve runs one model, exits on end of input and does not install dependencies. Append `--ple-ssd` after the hash to try SSD mode. Regenerate the plan on each PC.

## 6. Review RU/EN output

For Basalt Qwen4 in Dev Manager chat, try ScriptGuard Auto. Use Ban CJK only when Chinese, Japanese and Korean text is unwanted. Disable it for OCR, translation and quotations. Dev Manager chat flags suspicious characters without rewriting the answer. A follow-up still uses the selected model.

Save a UTF-8 draft. In Audion Dev Manager with Python 3.12 run the first command. Use the second only after starting local Inkling and checking its port.

~~~powershell
python -I -B -X utf8 .\Skill\check_text.py .\draft.md
python -I -B -X utf8 .\Skill\check_text.py .\draft.md --inkling 8081
~~~

The scanner flags Han characters, selected invisible characters and Cyrillic/Latin mixing. It skips marked code, links and quotes. Both missed issues and false positives are possible. Exit codes are 0 for no findings, 1 for review and 2 for an error. File limit 8 MiB. With --inkling, up to 30 flagged lines are sent in full to 127.0.0.1. Without system Python, replace python with `.\Portable\Python\python.exe` if included. Review suggestions manually, especially names and numbers. A null suggestion means no suitable replacement. The source stays unchanged.
