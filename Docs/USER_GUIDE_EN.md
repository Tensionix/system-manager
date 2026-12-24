# Audion Dev Manager — user guide

**Contents**

- [Application and model locations](#application-and-model-locations)
- [Task presets](#task-presets)
- [Testing a model and exporting to Excel](#testing-a-model-and-exporting-to-excel)
- [First local agent session](#first-local-agent-session)
- [Update and remove Local AI components](#update-and-remove-local-ai-components)
- [Connect Office OCR AI](#connect-office-ocr-ai)
- [Scenarios → Portable kit](#scenarios--portable-kit)
- [First launch](#first-launch)
- [Python and uninstalling software](#python-and-uninstalling-software)
- [Local AI → Servers](#local-ai--servers)
- [Local chat, IDE API and Codex MCP](#local-chat-ide-api-and-codex-mcp)
- [Single-PC workspace](#single-pc-workspace)
- [Model downloads](#model-downloads)
- [Starting](#starting)
- [The window](#the-window)
- [POWERSHELL 7](#powershell-7)
- [TERMINAL](#terminal)
- [PYTHON](#python)
- [IDE](#ide)
- [GIT](#git)
- [AI agents](#ai-agents)
- [DOWNLOADS](#downloads)
- [The folder of a portable build](#the-folder-of-a-portable-build)
- [Where things are](#where-things-are)
- [Keys](#keys)
- [Network and privacy](#network-and-privacy)

**Inkling Vision on Strata.** In Scenarios → Local agent, choose Strata → Inkling 2 Mini IQ3_S, enable Vision, select the native engine and point to Models. Start at 32K or try 16K if memory is tight. Review the download size, prepare the profile and start the server. Web opens Strata's chat. The GGUF is shared with llama.cpp. The wizard checks Strata's Vision v2 reader and two tokenizer files. SQ-10 remains text-only in the wizard.

**Moving data to another PC.** Keep one Dev Manager installation in TOOLS on each PC. Transfer Models and the optional Strata-components under AI. Start the application from TOOLS and select the local Models directory. Data-only transfers require no KIT.sha256, extra launcher or application copy. Choose the full portable kit only when a separate application is explicitly required.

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

## Task presets

Under **Scenarios → Local agent** or **Local AI → Servers**, select the GPU and choose a task. In the wizard this replaces the model selection with one model. It keeps the folder, client and port. Adjust settings and check additional models as needed. Review the size before downloading. Starting the server is a separate action.

| Preset | Model | Context / Web output | Reasoning |
|---|---|---|---|
| General assistant | Glimmer with Vision | 32K / 8K | medium |
| Programming | Glimmer | 64K / 16K | high |
| Complex tasks | Glimmer | 64K / 32K | xhigh |
| Documents and Vision | Glimmer with Vision | 128K / 16K | high |
| File sorting | Glimmer | 16K / 4K | low |
| Deep analysis | Glimmer IQ3_XXS on Strata | 16K / 8K | high |
| Long documents | Glimmer | 64K / 16K | medium |
| Agent work | Inkling | 32K / 8K | medium |
| Batch processing | Qwen4 | 16K / 4K | low |
| Document OCR | Gemma with Vision | 16K / 8K | auto |

All Glimmer tasks except Deep analysis use Basalt STQ 2.00 on compatible Blackwell devices and Strata IQ2_XS on other RTX GPUs with at least 12 GB. All Glimmer presets disable DFlash 2. For long documents you can select 128K manually after checking available memory. Document OCR starts an image model. Prepare PDF page images separately. Batch processing explicitly selects Qwen4 with engine defaults for acceleration on Basalt or the n-gram table on Strata. Inkling and Gemma use llama.cpp on GPUs without Basalt support.

The output limit includes reasoning. Generation settings apply to the built-in Web chat. BB and other IDEs control their own requests. Saving a running Glimmer profile includes the initial Web settings. Stop the server before switching tasks.

## Testing a model and exporting to Excel

1. Start the model in **Local AI → Servers**. Open **Benchmark**, choose a suite and output cap, then select **Run tests**. The tests use built-in examples and leave personal files and chats untouched.
2. **Quick** checks exact JSON for three documents. **Practical** covers 14 file tasks and two Russian corrections. **Extended** checks two code edits, four planning steps, a Vision card and three markers in a long input. The image is excluded from scoring when Vision is off. Answers are compared with reference values. Generated code is never executed.
3. **Auto** allows 1K for Quick and uses the profile cap otherwise. Enable one retry with a higher cap after truncation if the context allows. Expand **Results by task**. Green indicates a pass, red an incorrect answer, orange truncation and purple a loop. Check the reason on gray rows, including insufficient VRAM.
4. **JSON** saves the latest run. **XLSX** exports this session to Summary and Attempts. Save before closing the app. Match context, output cap, effort, Vision and DFlash for comparisons. TTFT includes the first reasoning fragment. Memory samples cover the entire GPU. Blanks indicate missing readings.

On Glimmer cards, Score measures the fraction of the BF16 result on three ISTA-DASLab tests. Top-1 measures next-token agreement with BF16 for Basalt. Compare values within each method. Hover for details.

In **Scenarios → Portable kit**, keep the launch check enabled. The wizard starts one model per engine from the new folder. A failed launch leaves the kit intact. Run Verify.cmd and repeat Quick on the target PC, especially for engines skipped on the donor.

## First local agent session

[Setup for a new computer and Codex](LOCAL_AGENT_START_EN.md) covers transfer, BB dependencies, Vision verification, the CLI plan and reviewing text with Inkling.

1. **Scenarios → Local agent**. Select the GPU, model directory and **Engine only · no IDE**. On a suitable RTX with 12 GB or more, try Glimmer 32K with Vision. Leave DFlash 2 off on 12 GB. **RTX 20–40** looks for compatible files already present. Check installers and download size before preparing.
2. **Local AI → Servers**. Confirm model and port, then click **Start**. To add an IDE, return to the wizard. Prepare **BB · Pi** with BB closed and launch **BB Local**. Stop the server before switching models.
3. **Benchmark → Run tests**. Start with three documents. Practical tests file operations and Russian text. Extended checks code edits, planning, Vision and long input. JSON saves one run. XLSX saves this session. Export before closing.

**BB Local** starts the installed BB with the Pi command on its process path and a dedicated profile. Regular BB works if Pi and the intended server are already configured. On `spawn pi ENOENT`, quit BB completely, check Node.js and prepare BB · Pi in the wizard. A Start menu shortcut is optional. A launch profile is separate from chat backups.

In Local agent and Portable kit, pick a family tab. The counters show how many variants are checked in each family. Switching tabs preserves selections. Each row groups builds by engine. Sizes refer to files on disk. Hover for details. In the kit, the engine checkboxes above the tabs select that engine across all families.

## Update and remove Local AI components

1. Choose the active folder under **Local AI → Models**. Open **Installed** and click **Check versions**. Check the path and build. Use the IDE or Engines product page to update or uninstall a Windows application.
2. Click **Start experiment** before trying a new component. Revisit the same folder after installation. A plus marks new portable components and weights. Ending tracking only clears the marks. An upgrade of an existing component does not add a mark.
3. Stop the server before replacement. **Update** checks the available release. Basalt requires Python 3.12. If preparation fails, the manager restores the previous directory. Strata Terminal and its model components have separate build numbers.
4. **Check revision** compares the SHA-256 of the same file in its original repository. Review the download size before saving changed weights alongside the original. The existing profile stays active. The new revision does not switch projectors, adapters or other model parts. Check compatibility before use.
5. Choose **Recycle**, then review the path, file count and size. Changed content invalidates the plan. Removing an engine leaves weights in place. Untracked files, protected dependencies and portable kit contents are excluded. Use Scenarios to plan a different kit.

Check available RAM with your usual applications running. If paging persists, close unused programs, reduce context or select smaller weights.

## Connect Office OCR AI

In **Local AI → Servers** select an image-capable model, enable Vision, note the port and start the server. In Audion Office OCR AI 2.1 or later open **OCR Check → Dev Manager** to check the model name on that port. Run a sample page via **Local OCR → Dev Manager**. Keep the server running for the batch. The connection uses `127.0.0.1`, normally on port 8081. No IDE or MCP registration is required. Disable paid APIs when comparing against Tesseract locally.

## Scenarios → Portable kit

Use this scenario to transfer a single folder to another PC. It creates an independent copy of Dev Manager. If the program and weights are already in place, point Servers to your existing model directory.

1. Choose the source Models directory and check individual variants for the target GPU. For example, an RTX 4070 can use Glimmer on Strata and Inkling or Gemma on llama.cpp. Basalt is available on compatible SM 12.0 Blackwell cards.
2. Check the actual engine path in the plan. The wizard can use Portable from the running manager or from an existing kit beside Models. Specify Portable explicitly if several copies exist.
3. Vision adds Q8_0 for Strata Glimmer, Vision v2 and the tokenizer for Strata Inkling IQ3_S, BF16 for Strata Qwen4 and matching projectors for llama.cpp. Basalt has built-in support. MTP / DFlash adds matching files for Gemma on llama.cpp and Glimmer on Strata. Shared files are copied once.
4. Choose a new folder on a local non-system volume, for example `E:\AI`. The picker adds AI to the chosen parent. An existing destination is refused. Review missing files and available space. Click **Build**, wait for SHA-256 verification and read the launch results for each engine if enabled.
5. Transfer the whole directory. Install the GPU driver, run **Verify.cmd** before updating, then **Dev Manager.cmd**. Check the local GPU, Models directory, port and a short reply. Recreate IDE and MCP connections as needed. Accounts and chat history are outside this kit.

## First launch

Run **Start.exe**. For a new local installation open **Scenarios → Local Agent**, confirm the GPU, choose a model directory and review the download size before installing.

At 1920 × 1080 with 150% scaling the journal can share the window with the selected page. Collapse the sidebar for more space. The progress bar stays under the tabs when you switch sections. Hover effects follow the Windows animation setting.

Use the ribbon for Environment, IDE, AI agents, Local AI, WSL & VM and Scenarios. Use the sidebar to choose a product or action.
The sidebar can collapse to icons. Python 3.12 is the initial primary interpreter. Install 3.13 and 3.14 alongside it.
The primary Python control selects the version for PATH and `py`. System PowerShell uses the LTS MSI channel, with
its PATH state and installer option visible on the PowerShell page.

In AI agents, use Memory & Sessions to back up conversations and notes, check them before reinstalling Windows and restore selected chats. Open ZIP, password-protected AIBAK or a folder with a version 1–3 manifest.

Choose a data-drive folder in WSL & VM. Its `VHDX` folder holds installed distributions, `Backup` holds TAR and VHDX images,
and `Config` holds WSL settings. Recover from folder previews disks that can be registered in place. If WSL holds a VHDX
open after stopping its distribution, the Distributions page can authorize an engine shutdown.

In Local AI, open Models and select a data volume. Dev Manager suggests the largest NVMe partition first, then SSD.
Strata previews the download and Basalt shows the size of its selected weight file. Servers starts with port 8081 for all three engines. Workspace starts with 8080. Check the actual URL. Connection checks the model list and saves a separate
OpenCode v2 configuration. Lemonade uses its official installer and its own model catalog. OpenVINO GenAI and
llama.cpp offer basic setup and links to lightweight models.

[Русский](USER_GUIDE_RU.md)

In **Scenarios**, run selected installers in order or set up Basalt and write a Markdown handoff for an agent on a client computer. [Scenario guide (Russian)](SCENARIOS_RU.md) · [Subscriptions and API options (Russian)](LLM_PROVIDERS_RU.md). The archive includes the agent instructions in `SKILL.md` at its root.

## Python and uninstalling software

In **Environment → Python → For the system**, check **First in PATH** and **py launcher**. **Dev Manager setting** is the saved preference. If 3.14 comes first, select the installed **3.12 → Make primary** in the top card and approve UAC. This puts its directory and Scripts first in machine PATH and sets `PY_PYTHON` for the current user. In a new console check `where.exe python`, `python --version` and `py -0p`. Use `py -3.13` and `py -3.14` to run the other versions.

Choose the installer version in **State**. With 3.12 as primary, installing 3.13 or 3.14 through the manager leaves them out of PATH. The right button offers installation or an update. If the latest version is unknown, it checks first.

**Remove…** on the left of the bottom action group displays the scope. Portable builds go to the Recycle Bin with their folder. IDEs use Windows uninstallers or the managed Herdr folder. AI CLI opens the agent removal page.

- **Uninstall Python 3.12…** uses WinGet for the selected version only. Select a new primary if necessary. Back up chats first because transfers require Python 3.12.
- **Python Nuke** covers detected versions, machine and user PATH entries, Python variables, caches, settings and supported Store packages for the current user. Review **Audit** and **Dry run**. Skipping WinGet still removes folders and edits the environment. Entries may remain in Windows Installed apps.
- **Remove all…** displays a fresh list. Recycle sends items to the Recycle Bin. Protected entries are skipped. Back up projects and close Python. Type `NUKE` and approve UAC. The user and plan must match. Package removal and registry changes cannot be undone. Repeat the audit after an error as some steps may already have completed.

## Local AI → Servers

1. Select Basalt, llama.cpp or Strata Terminal, a model and a device. Choose the parent model directory on a data drive, such as `D:\AI\Models`. It contains the `Basalt` and `llama.cpp` folders.
2. Check the context and port 8081. The base window is 16K. A selected profile may use more. Check available memory and make sure the port is free. Click **Start**. If automatic opening is enabled, the selected interface opens when the server is ready.
3. **Web** opens the Strata or llama.cpp interface. Basalt opens its dashboard. Enable **Dev Manager chat** before starting if you want the optional built-in chat and its generation settings. For an IDE on the same PC, copy **API** and **Model ID**. The API address on port 8081 is `http://127.0.0.1:8081/v1`.
4. Closing the browser tab leaves the server running. Click **Stop** before switching models, context or port. Closing Dev Manager normally ends the panel session. Manage the persistent server separately under **Scenarios → Basalt Server**.

### Generation in Web chat

Open **Generation** in the local launch card. The output limit includes reasoning and the final reply. Defaults use at most half the window, capped at 8K for Glimmer, 32K for Strata Qwen4 and 16K for other models. You can select up to 64K if there is room for input. For text conversations with a compatible tokenizer, Dev Manager checks the history and output limit before generation. The engine handles image tokens.

Expand **Generation** in the chat to change the next request without restarting. Auto leaves the reasoning budget to the engine. Uncapped removes the separate reasoning cap while retaining the total output limit. Manual accepts a positive token count below that limit. Available options depend on the engine and model. Gemma supports thinking on or off. Gemma Vision on llama.cpp runs with thinking off. Strata receives the output limit without extra parameters.

In JSON mode, ask for a single object. The chat shows available token counts and elapsed time. When the engine omits decode speed, the displayed average covers the entire request. Check the reply status for a budget overrun or interruption. Incomplete turns and invalid JSON are excluded from history and the prompt is restored for editing. These options only affect Dev Manager Web chat. IDE, CLI and MCP clients keep their own settings.

## Local chat, IDE API and Codex MCP

In **Scenarios → Workspace**, select an NVIDIA GPU and the model folder. Click **IDE · MCP ↓**. The helper commands require Python 3.12 and portable Basalt or llama.cpp. Use the server panel for Strata.

- **Chat without Codex.** In **IDE · Local AI**, select a profile, copy the chat command and run it in PowerShell on the GPU host. In text chat, `/reset` clears the conversation and `/exit` ends the session.
- **IDE API.** In the same panel, copy the API command and run it in PowerShell. Copy the printed Base URL and Model into a Chat Completions client. Check the new model ID after a restart. Press Enter to stop.
- **Codex.** In **Codex · Local AI**, check the files and connect MCP. Start a fresh chat. Verify the host with `audion_status`, then use `audion_ask` for text or `audion_vision` for an image. For Vision, put one PNG or JPEG up to 16 MiB in the `Vision-Inbox` subfolder of the model directory. Pass only the filename. Register MCP separately on each PC.

Codex can see MCP inputs and results. Use direct chat in a local terminal for confidential data. Check IDE logs and extensions separately. [Profiles, commands and connection checks in Russian](CODEX_LOCAL_RU.md).

## Single-PC workspace

[Inkling and Qwen4 compared (Russian)](LOCAL_AI_COMPARISON_RU.md) covers media tasks, text checks, accelerators and the 128K context test.

[Inkling 2 Mini on the RTX 5070 (Russian)](LOCAL_AI_TESTS_RU.md) covers engine selection, weights, throughput, memory use and harness tests.

In **Scenarios → Workspace**, select a device, one IDE and the agents you need. The star marks the lead agent. Changing the IDE refreshes the available sign-in methods. **No cloud** clears cloud agents. For an IDE-only setup, turn off local inference. Hand off tasks manually.

1. Choose a detected NVIDIA device or CPU. A saved profile records the GPU UUID. Recreate the selection if the device is unavailable on another computer.
2. Select a model, harness and package. A merged Inkling file already includes its specialization. In llama.cpp, choose IQ3_S alone or add one LoRA for the selected harness. Qwen4 on Strata needs one n-gram table. Basalt uses a single native file. No automatic safetensors conversion is performed.
3. Check the software list before installation. Skip installation on an existing workstation. Sign in through the original vendor client. Some harnesses require manual setup.
4. Type a model folder or use Choose. Suggest prefers the largest non-system NVMe partition, then SSD. Save on this PC creates the folder if needed and remembers it for this machine. A workspace profile may override the path. Download verifies size and SHA-256 and preserves differing files.
5. Start the local profile. Workspace initially uses port 8080. The separate Basalt server uses local port 8081 by default. Check the address displayed in the summary before configuring the IDE. For llama.cpp, use a suitable llama-server.exe on PATH or in Portable\llama.cpp. Workspace shows the resolved server path and skips WinGet if the server is available. Compare the IQ3_S base and IQ3_S + LoRA profiles with the same harness. Stop the first server before starting the second. Check API compares the model ID on /v1/models. Test a real request and a tool call in the IDE separately.
6. Save the JSON profile privately. It contains machine paths and a device UUID. Give local Codex a separate CODEX_HOME without ChatGPT credentials.

On compatible hardware, Workspace suggests Basalt with Inkling NVFP4-MX8 (DSpark) or Qwen4 NVFP4 (DFlash 2). For Strata start with Inkling ISTA-DASLab IQ3_S without a draft. Saved profiles keep your previous selection.

The default 16K context (16,384 tokens) covers both input and output. Select a preset up to 1M, including 256K and 512K, or enter 2,048 to 1,048,576 tokens. Check model and engine support, free memory and the client limit before increasing the window. Restart the model after changes and update the IDE profile. The client can use less than the server limit. For a persistent Basalt server apply the updated plan and re-export the client instructions.

To compare compact Strata weights, try ISTA-DASLab IQ3_S with and without DFlash 2. The former adds a separate dflash2.safetensors file. DFlash proposes tokens for the main model to verify. For Codex specialization choose Codex Q8_0 merged or a single LoRA with a compatible base.

## Model downloads

**For a profile**, use Download in Workspace. The app verifies the full set. If Inkling IQ3_S is already present, switching to IQ3_S + LoRA for Codex requires only the 26.75 MB adapter. Use the same context and response budget for both runs. In the [RTX 5070 trials](LOCAL_AI_COMPARISON_RU.md), both profiles completed the harder tasks with a 16K context and a 2,048-token response budget. Neither produced visible output within 768 tokens.

**For one file**, open **Local AI → Models → Catalog**.

1. Choose a folder outside Dev Manager on a local non-system drive. Save on this PC remembers the folder.
2. Select a file. Leave the repository field empty and use Check Source for upstream versions. To browse a public Hugging Face repository, enter its URL or `owner/repository`. Reset restores the built-in list.
3. Use **Download / Verify**. An on-disk label means the file exists. Verify its SHA-256 before use. Review the publisher, revision, path, size and digest before downloading. Keep at least 1 GiB free beyond the remaining download.
4. Download each shard separately. The catalog accepts GGUF and Basalt files with SHA-256 and specific DFlash 2 and SQ-10 sources. New or third-party files go under `HuggingFace/owner/repository/revision` for manual integration. The active profile stays unchanged.

### Recovery

- Repeat the same download in the same folder. The downloader resumes from `<name>.<SHA-256>.part` and assigns the final name after size and hash verification. Leave the partial file in place.
- A failed digest check marks the downloaded copy as `.invalid`. Retry the download. If an existing final file differs, choose another folder to preserve the original.
- For network failures, check connectivity and VPN access. Alternatively, download the pinned revision from the publisher, use the exact catalog path and verify it in the app.

### Other packages

For Inkling-2-Mini-SQ-10.strata choose Strata · SQ-10 · 10.47 GB. It runs one local file without DFlash. Strata may add tokenizer files on first launch. Choose Strata · SQ-10 · Local AI for an engine-managed installation. DFlash 2 is an optional draft model without Codex specialization. Check Magnitude against the installed runtime. Strata Qwen4 can start from the Servers panel. The portable kit includes **Qwen4.cmd** for Strata with Qwen4. Closing Dev Manager stops temporary llama.cpp and Basalt processes. Stop Strata explicitly. The persistent Basalt server has separate controls.

## Starting

Run **Start.exe** as a standard user. Windows displays a UAC prompt for system changes such as installing PowerShell 7, Python or VS Code for all users or configuring a Basalt firewall rule. Downloads, unpacking into a writable folder, editor settings and extensions normally need no elevation.

The language is taken from the system at the first start (Russian on a Russian Windows, English on any other). **RU | EN** at the top right switch it, the moon and the sun switch the theme. The font size (**a | A | A+**) is in **ABOUT**, the **SETTINGS** card. The choice is remembered.

A second start from the same folder does not open a second copy but shows the window of the running one: two installers at once would get in each other's way.

## The window

**The ribbon** selects the section, language and theme. The title bar and ABOUT show the product name and version.

**The sidebar** shows the products and pages in the selected section. Product rows show installed and available versions. A monitor identifies a system installation and a USB drive identifies a portable build. The coloured dot accompanies the installation and update status.

**The page of a section** begins with the mode switch — two buttons in one frame at the top left:

- **FOR THE SYSTEM** — the program is installed on the machine (or into the profile, where that is the idea) with its options;
- **PORTABLE** — the program is unpacked into a folder and installs nothing; the folder can be carried to another machine.

Under it — the cards of the chosen mode in two columns with a line between them; both columns belong to the mode chosen by the switch. On the left, what there is: the state (what is installed, where, which version is the latest, what lies in the downloads). On the right, what to do with it: the install options, and in the portable mode the folder and **UNPACKING** (how the build is unpacked from the archive in Download, its buttons). The cards both modes share — the PowerShell profile, the terminal font, the VS Code settings and extensions, GitHub CLI and the Git settings — stand in the same columns. In AI CLI the agents go left and right by turns; in ABOUT the program is on the left, the settings, keys and licence on the right. In a narrow window the columns stand one under the other: the left one first, then the right one.

**F1 DOCS** (this guide) and **ABOUT** are at the top right next to the language and theme controls. In a narrow window, look for the book and information icons. ABOUT includes settings for font size, startup version checks and the Audion settings folder.

**The footer** uses one row with **DOWNLOADS** on the left and **JOURNAL** on the right. Click DOWNLOADS or ABOUT again to return to the section.

The middle shows the latest message and available actions. **DOWNLOAD** saves the latest version to the Download folder. **INSTALL**, **UNPACK** or **UPDATE** uses the options on the current page and downloads missing files first.

During an operation, the middle shows its name and **STOP**. The progress bar below the top tabs stays visible across sections. A moving segment indicates that the total is unknown.

Blue buttons download files, green buttons install software, amber buttons update it and coral buttons flag removal. Hovering over the ribbon or sidebar highlights the button. The glint runs once and follows the Windows animation setting.

**The journal** opens on the right in a wide window and at the bottom in a narrow one. Drag its divider to resize it.
Use the chevron or **Ctrl+J** to show or hide it. It opens when an operation starts.
Daily logs and installer output are stored in `._runtime\logs`.

One long operation at a time: while a download or an install runs, the buttons that would start another are gray. **STOP** stops a download, an unpacking, the install of extensions. An installer running with administrator rights cannot be stopped: an install broken off half-way is worse than one let finish.

**An update** is the same button: **UPDATE** appears when the source has a newer version than the one installed. At an install, an update and an unpacking the author's settings go only into a file that has not changed since the program put it there: one changed in the program itself stays as it is, and the journal says "left as it is". The buttons **CARRY OVER SETTINGS**, **CARRY OVER PROFILE** and **SETTINGS ONLY** put the author's settings over it, the previous file set aside with the date in its name. A portable build is never replaced by an older one: when the version in Download is older than the one in the folder (with no network the file in Download is taken), the unpacking refuses.

## POWERSHELL 7

**For the system.** PowerShell 7 is installed from the MSI of the GitHub release — the same package WinGet installs, but with the options WinGet does not give. The options are the chips of the **INSTALL OPTIONS** card (amber — on):

| Option | What it gives |
|---|---|
| OPEN HERE | "Open PowerShell 7 here" in the menu of folders |
| RUN .PS1 | "Run with PowerShell 7" in the menu of .ps1 files |
| PWSH IN PATH | the `pwsh` command in any console |
| EVENT LOG | the messages of PowerShell in Event Viewer |
| MICROSOFT UPDATE | updates through Microsoft Update and WSUS — PowerShell is updated together with Windows |
| REMOTING | `Enable-PSRemoting`: opens a WinRM listener, so it stays off until you switch it on |
| NO TELEMETRY | telemetry off; if it was turned off earlier, the program sees that and does not turn it back on |

The choice survives updates: the package keeps it and puts it back at the next install, whoever does it — Microsoft Update or WinGet. What is on now the program reads where the installer itself writes (`HKLM\SOFTWARE\Microsoft\PowerShellCore\InstallerProperties`); the line under the chips says what **INSTALL** will change.

**INSTALL** takes the MSI from `Download` or downloads it, verifies its SHA-256 against the release and starts `msiexec` with a Windows elevation prompt. **REINSTALL** applies the selected options to the installed version. System update status follows the LTS MSI channel. Review the system PATH option before installation and the **PWSH IN PATH** status afterward. Open a new console to use the updated PATH.

Version 1.3.0 could fail with HTTP 404 when it tried to fetch an MSI for stable PowerShell 7.7.0. That release shipped Windows MSIX and ZIP builds. The system version check now follows the dedicated LTS MSI channel.

**Portable.** The zip of the same release is unpacked into a folder (`Portable\PowerShell` beside the program by default; the **Folder** field changes it). The portable PowerShell takes the user's profile and modules from Documents, as the installed one does. **START** opens it in a console of its own.

**The PowerShell profile** is shared by both modes: the script `Documents\PowerShell\Microsoft.PowerShell_profile.ps1` that runs at the start of every window. The Audion profile (`Presets\PowerShell`) — UTF-8 encoding, PSReadLine suggestions from the history as a list, history search with the arrows. **CARRY OVER PROFILE** puts it there (the previous one is set aside with the date in its name), **TAKE FROM THE MACHINE** makes the profile of this machine the preset. With the **Author's settings: the Audion profile** box (ticked by default) the profile is put at every install and unpacking too, unless you changed it after the program put it there; without it PowerShell 7 goes in clean and the profile on the machine is left alone.

## TERMINAL

**For the system.** Windows Terminal from the Microsoft Store. Windows 11 has it already and the Store updates it; when it is missing or old, the button by the version installs or updates it through WinGet (the same package, for the user, no administrator rights). The latest version here is the one WinGet gives: a release reaches it later than GitHub.

The **AUDION SETTINGS** card shows what is in the settings file (`Presets\Terminal\settings.json`: the Audion scheme with the orange cursor #FF9807, the Russian interface, three keyboard shortcuts, PowerShell by default, the Cascadia Mono font) and where it goes: the terminal keeps its settings in different places depending on where it came from (Store, Preview, unpacked). **CARRY OVER SETTINGS** puts the file into every one found; the previous settings are set aside beside them with the date in the name — an ordinary copy brings them back. The file is checked for valid JSON first. If the terminal is open, better close its windows: on exit it may write its state over them. **TAKE FROM THE MACHINE** makes the settings of this machine's terminal the preset — so the preset keeps up with what was changed in the terminal itself.

**Default terminal** (Windows 11) — the window console programs open in: **WINDOWS TERMINAL**, **WINDOWS CONSOLE** or **LET WINDOWS DECIDE**. Kept in the user registry, no rights needed. A portable Windows Terminal cannot be the default.

**Font** — Cascadia Code and Cascadia Mono with the NF (Nerd Font: icons in prompts and file lists) and PL variants from GitHub, for the user, no rights. A face Windows has already (Cascadia Mono in Windows 11) is not touched; the same files are not installed twice.

**Portable.** The zip of the GitHub release is unpacked into a folder (`Portable\Terminal` by default), a `.portable` file is put beside WindowsTerminal.exe — and the terminal keeps its settings in `settings\` beside itself. With the **Author's settings** box the Audion settings go there too; the same box in the **AUDION SETTINGS** card decides whether they go into the installed terminal after an install. Ticked by default; without it the terminal goes in clean, with its own settings. On an update `settings\` and `.portable` stay.

## PYTHON

Use **Version** to choose 3.12, 3.13 or 3.14 for downloading or installation. The installation uses a separate directory for each version, and Python 3.12 is the initial primary interpreter for PATH and plain `py`. Use `py -3.13` or `py -3.14` to run a side-by-side installation by version.

**For the system.** The python.org installer uses a separate directory for each version (`C:\Python312`, `C:\Python313` or `C:\Python314` by default). The installation PATH option applies to the primary version. To change it, select an installed version and apply it explicitly. Dev Manager moves that version and its `Scripts` folder to the front of system PATH and sets `PY_PYTHON` for plain `py`. Check `python --version` and `py --version` in a new console. The **Store stubs** status shows the state of the App Installer aliases.

Why 3.12: the runtimes inside the Audion projects are 3.12, and the wheel tag (cp312) has to match. After 3.12.10 python.org releases 3.12 as sources only, so the latest version here is the latest one with a Windows installer.

The **IN THE SYSTEM** card shows what usually breaks: every Python the registry knows (even those not in PATH), the py launcher, which python answers in a console, and the Store stubs. **UPDATE PIP OF ALL** updates pip of every Python the py launcher knows (where writing needs rights, Windows asks for them).

**Portable.** python.org's full archive (`python-3.N.M-amd64.zip`, the one the Python Install Manager takes) is unpacked into the folder of its version (`Portable\Python` for 3.12, `Portable\Python313` and `Portable\Python314` for the others by default): the whole Python with pip, nothing installed, nothing written to the registry. The Doc folder is not unpacked unless the **DOCUMENTATION** chip is on. On an update your packages (`Lib\site-packages` and `Scripts`) move to the new build. The py launcher does not see a portable Python — start it by the full path of python.exe or with **START**.

## IDE

Choose VS Code, bb, Zed, Passenger, Herdr, Orca or T3 Code in the sidebar. Each page shows its source and available actions. The VS Code extension picker groups extensions by task and puts AI extensions at the top.

### VS Code

**For the system.** Microsoft's installer — **FOR THE MACHINE** (for all users, needs administrator rights) or **INTO THE PROFILE** (no rights, only for you) — with every box of its wizard: the menus of files and folders, associations, `code` in PATH, a desktop shortcut. When VS Code is installed already, the installer is of its kind: one of the other kind would put a second copy beside it; to change the kind, uninstall the installed one first. Then the Audion settings and the extensions. The same or a newer version is installed already — the installer is not run, the settings and the extensions are done. The installer replaces the program, so VS Code has to be closed.

**Portable.** The archive is unpacked into a folder (`Portable\VSCode` by default), with a `data` folder beside Code.exe where the editor keeps its settings and extensions and writes nothing to the profile. The portable VS Code does not update itself — this program updates it: a fresh archive, the program replaced, `data` untouched.

**Settings and extensions** are shared by both modes. The settings are the file `Presets\VSCode\settings.json`; trust in folders is off in it (`security.workspace.trust.enabled`), so the editor does not ask about every folder. Whether they go in, and **ripgrep for Todo Tree** with them, is chosen in the window of the choice (below): Todo Tree finds its marks with ripgrep, whose path inside VS Code changes with every update, so a separately installed one is taken (none — WinGet installs it) and its path is written into the settings. The same **Author's settings** box stands right on the page too, in the card of the install of each mode.

**TAKE FROM THE MACHINE** makes the settings, keys (`keybindings.json`) and snippets of this machine's VS Code the preset — the installed or the portable one, by the mode of the page; the machine's path of ripgrep is left out. The keys and snippets of the preset go along with the settings. **UPDATE EXTENSIONS** updates every extension now by VS Code itself (`code --update-extensions`); usually they update by themselves too — `extensions.autoUpdate` is on in the Audion settings.

The extensions come from three lists in `Presets\VSCode`: **CORE** (`extensions.txt`, installed always), **AI AGENTS** (`extensions-ai.txt`: Claude, Codex and Kilo Code by default; Grok by request, a panel over a separate Grok Build CLI) and **BY REQUEST** (`extensions-optional.txt`). Kilo Code takes the models of many providers by an API key or through the Kilo gateway, and the Codex and Grok subscriptions connect to it officially; do not connect a Claude subscription to it — Anthropic does not allow working by it through third-party agents and bans the account for it (Claude in Kilo Code — by an API key only).

What goes in is ticked in a window of its own: on top **Author's settings** and **ripgrep for Todo Tree**, below every extension of the three lists by sections, the buttons **ALL**, **BY THE LISTS** (as the lists mean it) and **CLEAR ALL**, and a count of what is ticked and installed already. The window opens before **INSTALL**, **REINSTALL** and **UNPACK** (its button below starts the install), before **EXTENSIONS ONLY** (without the settings) and by **CHOOSE EXTENSIONS** (the **SAVE** button) — it stands in the card of the install beside the count of what is ticked, under the **Author's settings** box. The ticks are kept in the settings of the program when the window is left by its button; **CANCEL** or a closed window leave everything as it was and start nothing — the journal says "the install was not started - the window of the choice was closed". **UPDATE** (VS Code is there and a newer version is out) goes without the window: only the program is replaced, the settings and the extensions are left alone — VS Code updates its extensions itself. The tip of a section's name says why exactly these are in it, the tip of a tick gives the full identifier and whether the extension is installed. The lists can be edited (the **LISTS** button): one line — one identifier, a heading `# --- Name ---` opens a section.

## GIT

**For the system.** Git for Windows from the GitHub release for the whole machine, with the boxes of its installer's wizard: Git in PATH, the VS Code editor, branch main, CRLF line endings, Git Credential Manager, Windows certificates, the file system cache, symbolic links (off), the Explorer menu, Git LFS, associations, a Git Bash profile in Windows Terminal, a desktop shortcut (off). Each box goes to the installer as its own key. The latest is installed already — the installer is not run; **REINSTALL** changes the boxes of an installed Git. Needs administrator rights.

**Portable.** PortableGit of the same release unpacks itself beside the folder (`Portable\Git` by default) and takes its place: Git, Git Bash and all it needs in one folder.

**GitHub CLI** (`gh`) is installed in the mode of the page: the MSI of the release for the system or the zip into `Portable\GitHub CLI`, checked against the checksums of the release. **SIGN IN** opens `gh auth login --web` in a console window of its own: gh shows a one-time code, entered in the browser on github.com — after that both `gh` and Git go to GitHub with this sign-in. **SIGN OUT** — `gh auth logout`.

**Git settings** — the preset `Presets\Git\gitconfig` (line endings, long paths, Cyrillic in file names, the editor, branch main, UTF-8). **CARRY OVER SETTINGS** puts the keys into the global settings one by one (`git config --global`): the name, e-mail and sign-in in `~\.gitconfig` stay. The **Author's settings: the Audion gitconfig** box (ticked by default) does it after every install and unpacking too — except the keys you changed after the program set them: they stay yours; without it Git goes in clean. Beside each key is what is in force for you now. **TAKE FROM THE MACHINE** makes the global settings of this machine the preset — without the personal and machine ones (user, credential, url, http and anything that looks like an address with a login or a token).

## AI agents

To install OpenCode, use **Scenarios → Install → OpenCode**.

**Chat and memory transfers** require Python 3.12. Use a system or portable installation from Environment.

1. In **Memory & Sessions → Back up**, choose a folder on another disk, a network share or a locally synced folder. Detect local AI data. All detected chats including archived conversations, memory, instructions and skills are selected initially. For individual conversations use **Chats only**, clear the selection and tick the desired chats. Filtering alone does not change the selection.
2. **Memory only** selects Markdown notes and instructions from local profiles. Sessions, databases and standard generated Codex summaries are excluded. External note libraries are not included automatically. Expand the profile data section to select additional components.
3. **Save** shows the scope and destination. Plain ZIP is unencrypted. For AIBAK select **Protect with password** and enter at least 12 characters twice. Keep the password separately. It cannot be recovered. The app verifies archive integrity and separately reports whether it could read the conversations. If a record is truncated, the backup retains the original file. **Read** shows the text up to the damaged record. Confirm cloud upload separately with the provider.
4. Before reinstalling, open **Restore**, select the folder and backup, then choose **Verify backup**. Enter the password first for AIBAK. The viewer creates a temporary unencrypted ZIP and deletes it when you close the reading window. **Read** opens searchable conversation text offline without contacting a model. Review warnings. File verification does not guarantee visibility in the client.
5. On the new machine select the folder again. Close affected clients. Backups with chats default to **Chats only**. To restore one conversation, choose **Clear all** and tick the desired chat. During restore this button also clears profile data selections. If paths changed, select a project in the filter and choose **Remap project**. Copy project sources separately. Review the plan. New local chats are preserved and conflicts skipped. To replace a chat, select just that chat and explicitly allow replacement. Replacing notes or other profile data requires separate permission. Check the conversation title and category list before confirming. Divergent branches are not joined automatically.
6. **Check in client** checks selected local IDs without importing again. Codex checks the active or archived list and reads at least one turn. Grok checks export. Claude Code checks file presence. Open the client to confirm the chat. Cloud ChatGPT chats and standalone Claude Desktop metadata cannot be restored natively.
7. To roll back, select the local import journal. Subsequent changes to files block ordinary rollback. Journals and recovery files are stored locally outside AIBAK. Protect them like the original profile. Only import settings, skills and automations from trusted sources.

**AI agents → Uninstall**. To switch accounts, try signing out first.

1. Select **Check**, then **Plan**. Codex Nuke and Claude Nuke remove the selected desktop MSIX package and verified local data for the current Windows user. The shared CLI profile stays. Cloud conversations, device identifiers and other Windows accounts remain unchanged.
2. **Back up** opens the transfer page with the agent selected. Choose a destination outside the removal plan and verify the backup as described above. Claude Desktop metadata cannot restore sign-in, Cowork files or all chat history. Return to **Uninstall** and close the client.
3. Choose the CLI installation. PATH identifies the active copy. Signed native installations in catalog locations are supported. Bundled, npm and unrecognized copies are diagnostic only. **Uninstall CLI** keeps the profile. Only Claude Code offers **Also remove the Claude Code profile**. This removes local chats, settings, sign-in, skills and memory. External storage is preserved.
4. Review the paths. For desktop removal or full Claude Code cleanup, state your backup decision and type the name displayed in the prompt. Review any changed plan again. After Windows uninstalls the package, Dev Manager recycles verified leftovers. Check the report for remaining commands, especially if multiple copies were installed. Keep the Recycle Bin intact until you have verified your data.

The agents of the console: **Claude Code**, **Codex**, **Grok Build** and, last, **Antigravity CLI** (`agy`, Google's agent that succeeded Gemini CLI). The section has no modes: the agents live in the user profile and install with no administrator rights.

Each agent shows its version against the latest, its sign-in and its buttons:

- **INSTALL / UPDATE** — with its authors' installer (PowerShell, `irm … | iex`) as their documentation gives it; an installed one is updated with its own command (`claude update`, `grok update`, `agy update`; Codex — with the same installer). After an update the version is read anew and compared with the latest: when the command failed or the version did not move, the program runs the authors' installer, and when the old version is still there after it, the operation ends failed, not done. The folder of the program is added to the user PATH when the installer did not do it.
- **SIGN IN** — OAuth in the browser with your subscription: the CLI's own sign-in command runs in a console window of its own (`claude auth login`, `codex login`, `grok login --oauth`). Antigravity CLI has no sign-in command of its own: `agy` itself starts, and with no saved sign-in it opens Google's sign-in page.
- **SIGN OUT** — sign out of the account (after a question). Antigravity CLI has no such button: sign out with the `/logout` command in `agy` itself.
- **START** — the agent in a console window of its own.

Whether an agent is signed in the program sees only by the file of its sign-in being there; the file itself is never read. Antigravity CLI keeps its sign-in in the Windows Credential Manager — the program does not check it. **INSTALL** at the bottom installs and updates every agent ticked with **WITH THE BUTTON BELOW**; Antigravity CLI is not ticked by default and is not counted in the summary of the section on top until it is installed.

## DOWNLOADS

What is downloaded into the `Download` folder beside the program: installers and portable archives, their size and date. The sections take the newest file of their kind from it and remove the previous one of the same kind when a new one is downloaded. A file from the folder is checked before an install: against the published SHA-256 where the source gives one, else against the sum written down at its download; one that does not match is removed and downloaded again. The folder can be carried to another machine with the program — installing then needs no network; a file changed since its download is not taken without the network. **TO THE RECYCLE BIN** and **ALL TO THE RECYCLE BIN** move files to the Recycle Bin.

## The folder of a portable build

The **Folder** field of the portable mode takes a path on Enter or when you leave the field; **CHOOSE…** opens a folder picker, **DEFAULT** goes back to `Portable\<program>`. An empty folder will do, or a folder where this program is unpacked already: an update replaces its files, so a folder of other things is never touched. The root of a drive will not do. The new build is unpacked beside and takes the place of the folder whole; when something fails (a file of the folder is open, say), the previous build stays with all its data. **TO THE RECYCLE BIN** moves a portable build to the Recycle Bin (with its settings), not while it runs.

## Where things are

| Path | What is there |
|---|---|
| `Start.exe` | starts the program |
| `App\` | the program itself (its own .NET runtime, nothing to install) |
| `config\settings.json` | your choices: language, theme, modes, folders, options, the marks of extensions |
| `Presets\` | the settings of Windows Terminal, VS Code (with keys and snippets) and Git, the PowerShell profile, the lists of extensions — what the program carries over |
| `Download\` | downloaded installers and archives |
| `Portable\` | portable builds (unless another folder is named) |
| `._runtime\logs\` | the journal by days and the logs of the installers |

## Keys

| Key | What it does |
|---|---|
| F1 | this guide |
| Ctrl+1 … Ctrl+6 | the sections POWERSHELL 7, TERMINAL, PYTHON, VS CODE, GIT, AI CLI |
| Ctrl+7, Ctrl+8 | DOWNLOADS, ABOUT |
| Ctrl+J | the journal |
| Esc | back to the section |

## Network and privacy

Dev Manager contacts software and model sources for version checks and downloads. These include GitHub, WinGet, vendor sites and Hugging Face. It caches version results for six hours. To disable automatic checks, turn off **About → Check versions at start**.

Use direct chat for local conversations without a cloud agent. Codex sees requests and responses sent through MCP. IDEs, extensions and cloud agents may send data according to their settings. For use on one PC, keep the API on `127.0.0.1`. Other processes on that computer can reach it.

If a download stalls, check your connection and whether the source is accessible through a VPN. You can download the installer from the vendor and install or update the program manually.
