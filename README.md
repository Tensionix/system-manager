# Audion Dev Manager

<!-- audion:release -->
<p align="center">
  <a href="https://audion.dev/downloads/system-manager"><img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0b6db8?style=flat-square&logo=windows&logoColor=white"></a>
  <a href="https://github.com/Tensionix/system-manager/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/Tensionix/system-manager?style=flat-square&label=release&color=2a7488"></a>
  <a href="https://github.com/Tensionix/system-manager/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/Tensionix/system-manager/total?style=flat-square&label=downloads&color=5fd08a"></a>
  <a href="https://github.com/Tensionix/system-manager/blob/main/LICENSE"><img alt="License" src="https://img.shields.io/github/license/Tensionix/system-manager?style=flat-square&color=5fd08a&cacheSeconds=3600"></a>
</p>

**Version 2.29.0** · 2026-12-24 · 66.9 MB

- [Direct download](https://audion.dev/get/system-manager/2.29.0/Audion_Dev_Manager_v2.29.0_Full.zip) — unmetered, no rate limits
- [Project page](https://audion.dev/downloads/system-manager) — every version and how to install

<p align="center"><img src="Docs/screenshot.png" alt="The program window" width="560"></p>

`SHA-256: ecdc03aaa0b038a7b5a7729007b775b13b222ca0903f0c9cd80e8968aebf47e1`

---

An **Audion** tool, published by [Tensionix](https://github.com/Tensionix).
<!-- /audion:release -->


[English README](Docs/README_EN.md) · [User Guide](Docs/USER_GUIDE_EN.md) | [Русский README](Docs/README_RU.md) · [Руководство](Docs/USER_GUIDE_RU.md)

**Contents**

- [First local agent session](#first-local-agent-session)
- [Scenarios → Portable kit](#scenarios--portable-kit)
- [Starting](#starting)
- [Single-PC workspace](#single-pc-workspace)
- [Model downloads](#model-downloads)
- [Why](#why)

**Inkling Vision on Strata.** In Scenarios → Local agent, choose Strata → Inkling 2 Mini IQ3_S, enable Vision, select the native engine and point to Models. Start at 32K or try 16K if memory is tight. Review the download size, prepare the profile and start the server. Web opens Strata's chat. The GGUF is shared with llama.cpp. The wizard checks Strata's Vision v2 reader and two tokenizer files. SQ-10 remains text-only in the wizard.

**Moving data to another PC.** Keep one Dev Manager installation in TOOLS on each PC. Transfer Models and the optional Strata-components under AI. Start the application from TOOLS and select the local Models directory. Data-only transfers require no KIT.sha256, extra launcher or application copy. Choose the full portable kit only when a separate application is explicitly required.

**One application, separate weights.** Open `Start.exe` in your permanent application directory, for example `S:\TOOLS\Audion Dev Manager`. In **Local AI → Servers → Model folder**, select `S:\AI\Models` and click **Save on this PC**. Use your actual paths. If both directories survive a Windows reinstall, reuse them without making another copy.

[Русский](Docs/README_RU.md) · [User guide](Docs/USER_GUIDE_EN.md)

Audion Dev Manager sets up development tools, IDEs, AI agents, Local AI and WSL on Windows. The installer pages expose the options for each tool and apply profiles and extensions where available.

## First local agent session

[Setup for a new computer and Codex](Docs/LOCAL_AGENT_START_EN.md) covers transfer, BB dependencies, Vision verification, the CLI plan and reviewing text with Inkling.

1. **Scenarios → Local agent**. Select the GPU, model directory and **Engine only · no IDE**. On a suitable RTX with 12 GB or more, try Glimmer 32K with Vision. Leave DFlash 2 off on 12 GB. **RTX 20–40** looks for compatible files already present. Check installers and download size before preparing.
2. **Local AI → Servers**. Confirm model and port, then click **Start**. To add an IDE, return to the wizard. Prepare **BB · Pi** with BB closed and launch **BB Local**. Stop the server before switching models.
3. **Benchmark → Run tests**. Start with three documents. Practical tests file operations and Russian text. Extended checks code edits, planning, Vision and long input. JSON saves one run. XLSX saves this session. Export before closing.

**BB Local** starts the installed BB with the Pi command on its process path and a dedicated profile. Regular BB works if Pi and the intended server are already configured. On `spawn pi ENOENT`, quit BB completely, check Node.js and prepare BB · Pi in the wizard. A Start menu shortcut is optional. A launch profile is separate from chat backups.

## Scenarios → Portable kit

Use this scenario to transfer a single folder to another PC. It creates an independent copy of Dev Manager. If the program and weights are already in place, point Servers to your existing model directory.

1. Choose the source Models directory and check individual variants for the target GPU. For example, an RTX 4070 can use Glimmer on Strata and Inkling or Gemma on llama.cpp. Basalt is available on compatible SM 12.0 Blackwell cards.
2. Check the actual engine path in the plan. The wizard can use Portable from the running manager or from an existing kit beside Models. Specify Portable explicitly if several copies exist.
3. Vision adds Q8_0 for Strata Glimmer, Vision v2 and the tokenizer for Strata Inkling IQ3_S, BF16 for Strata Qwen4 and matching projectors for llama.cpp. Basalt has built-in support. MTP / DFlash adds matching files for Gemma on llama.cpp and Glimmer on Strata. Shared files are copied once.
4. Choose a new folder on a local non-system volume, for example `E:\AI`. The picker adds AI to the chosen parent. An existing destination is refused. Review missing files and available space. Click **Build**, wait for SHA-256 verification and read the launch results for each engine if enabled.
5. Transfer the whole directory. Install the GPU driver, run **Verify.cmd** before updating, then **Dev Manager.cmd**. Check the local GPU, Models directory, port and a short reply. Recreate IDE and MCP connections as needed. Accounts and chat history are outside this kit.

## Starting

`Start.exe`. The details are in the [user guide](Docs/USER_GUIDE_EN.md).

1. For a new installation open **Scenarios → Local Agent**. Check the engine, destination and download size. Start with one model.
2. For chat open **Local AI → Servers**, select a model, enable **Dev Manager chat** and click **Start**. To use the engine interface leave the chat option off. Use **BB LOCAL** to launch BB with Pi.
3. For a one-off Codex task connect [MCP (Russian)](Docs/CODEX_LOCAL_RU.md) and verify the host with `audion_status`.

Use the agent skill (`SKILL.md` in the archive root) or [the scenario guide in Russian](Docs/SCENARIOS_RU.md) to run selected installers in order and set up a Basalt server with a Markdown handoff for client machines.

From the extracted folder, use PowerShell to check hardware, available profiles and MCP registration. These commands do not install anything or load weights.

```powershell
.\App\AudionSystemManager.exe --workspace agent-recommend vision | Out-String
.\App\AudionSystemManager.exe --workspace catalog | Out-String
.\App\AudionSystemManager.exe --local-ai registration | Out-String
```

## Single-PC workspace

[Inkling 2 Mini on the RTX 5070 (Russian)](Docs/LOCAL_AI_TESTS_RU.md) covers weights, engines, throughput, memory usage and harness tests.

Open **Scenarios → Workspace** and choose a device, one IDE and the agents you need. The star marks the lead agent. Changing the IDE refreshes sign-in options. **No cloud** clears cloud agents. Turn off local inference to skip the engine and weights. Hand off tasks manually.

## Model downloads

Use **Scenarios → Workspace** for a complete profile or **Local AI → Models → Catalog** for individual files and public Hugging Face repositories. Select a non-system drive outside Dev Manager. Repeat the same download in the same folder to resume.

Basalt supports Glimmer, Inkling, Qwen4 and Gemma in engine-specific packages. Strata and llama.cpp can share the Inkling IQ3_S base. Compare the llama.cpp profiles with and without a single LoRA. [Download and recovery](Docs/USER_GUIDE_EN.md#model-downloads) · [RTX 5070 results in Russian](Docs/LOCAL_AI_COMPARISON_RU.md)

## Why

A package manager installs a program but does not set it up. An installer wizard offers options nobody remembers half a year later. And the settings after the install are put together again on every machine. The program takes all of that on itself.

| Section | For the system | Portable |
|---|---|---|
| POWERSHELL 7 | LTS MSI for the whole machine with an explicit `pwsh` PATH option | release ZIP with the Audion profile |
| TERMINAL | Windows Terminal from the Store (or through WinGet) and the Audion settings in every terminal found; the default terminal; Cascadia Nerd Font | the zip of the release in a folder, settings beside it |
| PYTHON | 3.12 is the initial primary version for PATH and `py`. Install 3.13 and 3.14 in separate folders. Use `py -3.13` or `py -3.14` to run them. Choose the primary interpreter explicitly | python.org's full archive with pip |
| IDE | VS Code with settings and grouped extensions, plus bb, Zed, Passenger, Herdr, Orca and T3 Code | VS Code archive with its `data` folder |
| GIT | Git for Windows with every box of its wizard; GitHub CLI with sign-in in the browser; the Audion Git settings, the personal ones left alone | PortableGit in a folder, GitHub CLI beside it |

**AI agents** lets you install Claude Code, Codex, Grok Build and Antigravity CLI, sign in and transfer memory and sessions. For OpenCode, use **Scenarios → Install → OpenCode**. See the [provider guide in Russian](Docs/LLM_PROVIDERS_RU.md) for documented sign-in methods and API options.

**Local AI** sets up Strata, Basalt, Lemonade, OpenVINO GenAI and llama.cpp and helps choose a data volume and configure clients. **WSL & VM** covers distribution setup, TAR/VHDX import and export, and virtual machine modes.

Windows asks for administrator rights for machine-wide installation and actions such as configuring the Basalt firewall rule. Installers go to `Download` and portable builds to `Portable`. The portable kit includes the selected weights. If you copy only the program folder, transfer the models separately. Check the device and model path on the target PC.
