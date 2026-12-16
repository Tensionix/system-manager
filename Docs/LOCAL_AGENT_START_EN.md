# Local agent from scratch or from a portable kit

**Contents**

- [1. Start here](#1-start-here)
- [2. Choose a model by available memory](#2-choose-a-model-by-available-memory)
- [3. First chat and Vision check](#3-first-chat-and-vision-check)
- [4. Troubleshooting](#4-troubleshooting)
- [5. Reproducible Codex session](#5-reproducible-codex-session)
- [6. Review RU/EN output](#6-review-ruen-output)

Start with one model on one computer. Choose Web for a quick chat or BB with Pi for project work. This route needs neither a cloud model account nor MCP registration. Replace E:\AI throughout with the actual location.

## 1. Start here

**Existing kit.** Copy the entire AI directory to a local data drive. E:\AI should contain Verify.cmd, Dev Manager.cmd, KIT.sha256, Models and Audion Dev Manager side by side. Strata also needs Strata-components. Run Verify.cmd before updating anything. Wait for **SHA-256 OK**. This may take several minutes. Then run Dev Manager.cmd. Shortcuts from the original PC may contain obsolete paths.

**Application only.** Run Start.exe and open **Scenarios → Local agent**. Choose the Models directory, GPU, one model and a client. Review download size and installations. **Prepare** retrieves missing files and checks weights. To move to another computer, use the portable kit scenario with an empty destination. The kit contains the models and engines selected at build time. Read README.md for its inventory.

**Before starting** run `nvidia-smi`. If the card is missing, check the driver. The verified CUDA 13 q4_lite component requires driver 580.65 or later. RTX branding alone does not establish compatibility. Stop other inference servers and release VRAM. A first run on a new PC can require network access, IDE dependencies and auxiliary Strata files.

## 2. Choose a model by available memory

In **Scenarios → Local agent**, check the RTX and the folder **E:\AI\Models**. **RTX 20–40** suggests a profile using files already present. The button downloads nothing. These are conservative starting thresholds. Manual selection is available.

| Profile | RAM total / available | VRAM total / free | Context |
|---|---|---|---|
| Qwen4 35B A3B, Strata | 60 / 42 GiB | 11,500 / 9,500 MiB | 64K |
| Inkling 2 Mini, llama.cpp | 24 / 14 GiB | 5,800 / 4,096 MiB | 16K |

If neither fits, review the files and available memory. Try 16K or 8K and a lighter model manually. Reducing context does not shrink the weights. Compatible SM 12.0 GPUs can also run Basalt if included.

Strata Qwen4 uses three paths relative to Models. Text needs the first two.

- `Qwen4-35B-A3B-GSQ-RCO-IQ3_XXS-00001-of-00002.gguf` holds the 15.54 GB main weights.
- `ngram\Qwen4-35B-A3B-ngram-Q8_0.gguf` holds the 21.76 GB PLE table. Keep its original name and location.
- `mmproj-BF16.gguf` is the 0.90 GB Vision projector for reading images. Image generation is separate.

Allow roughly 20 GiB plus a margin for first-run preparation in Models\Strata. On a clean RTX 5070 test the checksum took 27 seconds, planning about 6 seconds and preparation plus startup 108 seconds. Wait for readiness before opening another instance. Start with **PLE Auto**. If RAM is scarce, open **Generation**, select **PLE from SSD** and restart the server. This requests disabling automatic table placement in RAM. OS caching can still occur. DFlash starts off. Strata Inkling here is text only. For Inkling images use llama.cpp with its projector or compatible Basalt.

## 3. First chat and Vision check

1. Choose one starting model, **Web** or **BB · Pi**, context and port 8081. Enable Vision for the image test. Expect **0 bytes** of new weights for a complete kit. If the plan lists gigabytes, check the path, selected models and options before approval.
2. Close BB completely before preparing it. Review dependencies and click **Prepare**. The wizard may install BB, Git, Node.js ≥ 22.19 and Pi. It creates a new machine-specific profile under Models\Clients. BB setup enables built-in Memory and the full-trust third-party Memory Explorer plug-in. It disables automatic thread titles, commit messages and the voice service across BB projects. Use Web if you prefer to avoid these changes. Web can be tested without an IDE.
3. Click **Servers**, confirm GPU, model, context, Vision and port, then **Start**. Wait for readiness. In **Local AI → Servers** open **Web** or run **BB Local.cmd** from the kit root. Select Pi with the local model in BB and start a fresh chat. The standard Start menu shortcut may not locate this copy of Pi.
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

Read START.md and the SKILL.md inside Audion Dev Manager. Start in the verified kit root. Never reuse another PC’s GPU UUID. Append the GPU index after bb if there are multiple RTX cards. Replace bb with web for a server without BB. Inspect first.

~~~powershell
Set-Location 'E:\AI'
$env:AUDION_SYSTEM_ROOT = Join-Path $PWD 'Audion Dev Manager'
$env:STRATA_COMPONENTS_DIR = Join-Path $PWD 'Strata-components'
$exe = Join-Path $env:AUDION_SYSTEM_ROOT 'App\AudionSystemManager.exe'
$file = Join-Path $env:TEMP "local-agent-$PID.json"
$req = & $exe --workspace kit-profile bb | ConvertFrom-Json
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

For Basalt Qwen4 in Web, try ScriptGuard Auto. Use Ban CJK only when Chinese, Japanese and Korean text is unwanted. Disable it for OCR, translation and quotations. Web flags suspicious characters without rewriting the answer. A follow-up still uses the selected model.

Save a UTF-8 draft. In Audion Dev Manager with Python 3.12 run the first command. Use the second only after starting local Inkling and checking its port.

~~~powershell
python -I -B -X utf8 .\Skill\check_text.py .\draft.md
python -I -B -X utf8 .\Skill\check_text.py .\draft.md --inkling 8081
~~~

The scanner flags Han characters, selected invisible characters and Cyrillic/Latin mixing. It skips marked code, links and quotes. Both missed issues and false positives are possible. Exit codes are 0 for no findings, 1 for review and 2 for an error. File limit 8 MiB. With --inkling, up to 30 flagged lines are sent in full to 127.0.0.1. Without system Python, replace python with `.\Portable\Python\python.exe` if included. Review suggestions manually, especially names and numbers. A null suggestion means no suitable replacement. The source stays unchanged.
