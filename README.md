# Audion Dev Manager

<!-- audion:release -->
<p align="center">
  <a href="https://audion.dev/downloads/system-manager"><img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0b6db8?style=flat-square&logo=windows&logoColor=white"></a>
  <a href="https://github.com/Tensionix/system-manager/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/Tensionix/system-manager?style=flat-square&label=release&color=2a7488"></a>
  <a href="https://github.com/Tensionix/system-manager/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/Tensionix/system-manager/total?style=flat-square&label=downloads&color=5fd08a"></a>
  <a href="https://github.com/Tensionix/system-manager/blob/main/LICENSE"><img alt="License" src="https://img.shields.io/github/license/Tensionix/system-manager?style=flat-square&color=5fd08a&logo=apache&logoColor=white&cacheSeconds=3600"></a>
</p>

**Version 2.18.1** · 2026-12-13 · 64.7 MB

- [Direct download](https://dl.audion.dev/system-manager/2.18.1/Audion_Dev_Manager_v2.18.1_Full.zip) — unmetered, no rate limits
- [Project page](https://audion.dev/downloads/system-manager) — every version and how to install
- [GitHub release](https://github.com/Tensionix/system-manager/releases/tag/v2.18.1)

<p align="center"><img src="Docs/screenshot.png" alt="The program window" width="560"></p>

`SHA-256: 4137b9ab14d9b8982ad87065885baada41c82fade9ee96601c699b7e79051a0e`

---

An **Audion** tool, published by [Tensionix](https://github.com/Tensionix).
<!-- /audion:release -->


[English README](Docs/README_EN.md) · [User Guide](Docs/USER_GUIDE_EN.md) | [Русский README](Docs/README_RU.md) · [Руководство](Docs/USER_GUIDE_RU.md)

Audion Dev Manager sets up development tools, IDEs, AI agents, Local AI and WSL on Windows. The installer pages expose the options for each tool and apply profiles and extensions where available.

## Scenarios → Portable kit

Check each model you need or check an engine to select the entire group. Choose for the target GPU. Basalt requires SM 12.0. Select your Models folder. The app looks for `Audion Dev Manager\Portable` beside Models and falls back to its own Portable directory. You can override this path.

Add llama.cpp Vision projectors or Gemma MTP as needed. Shared weights are counted once. Choose a new folder on a local non-system drive. The picker appends AI to its parent. Review space and missing files, then click **Build**. Install missing components separately in Local AI.

The copy includes Dev Manager and selected runtimes. After transfer, install the NVIDIA driver, run **Verify.cmd** before updating anything, then **Dev Manager.cmd**. Select the GPU and model under Local AI → Servers. Use **Qwen4.cmd** for Strata Qwen4. Strata may request extra files on first use. Configure IDEs, accounts and MCP separately.

## Starting

`Start.exe`. The details are in the [user guide](Docs/USER_GUIDE_EN.md).

1. For a new installation open **Scenarios → Local Agent**. Check the engine, destination and download size. Start with one model.
2. For chat open **Local AI → Servers**, select a model, click **Start**, then **Web**. Use **BB LOCAL** to launch BB with Pi.
3. For a one-off Codex task connect MCP and verify the host with `audion_status`.

Use the agent skill (`SKILL.md` in the archive root) or [the scenario guide in Russian](Docs/SCENARIOS_RU.md) to run selected installers in order and set up a Basalt server with a Markdown handoff for client machines.

From the extracted folder, use PowerShell to check hardware, available profiles and MCP registration. These commands do not install anything or load weights.

```powershell
.\App\AudionSystemManager.exe --workspace inventory | Out-String
.\App\AudionSystemManager.exe --workspace catalog | Out-String
.\App\AudionSystemManager.exe --local-ai registration | Out-String
```

## Single-PC workspace

Open **Scenarios → Workspace**. Choose a device, one IDE, cloud clients and a lead agent. With local inference disabled the plan skips the engine and weights. No cloud agents are required. Tasks are handed off manually.


## Model downloads

Use **Scenarios → Workspace** for a complete profile or **Local AI → Models → Catalog** for individual files and public Hugging Face repositories. Select a non-system drive outside Dev Manager. Repeat the same download in the same folder to resume.

Basalt has native Inkling and Qwen4 packages. Strata and llama.cpp can share the Inkling IQ3_S base. Compare the llama.cpp profiles with and without a single LoRA. [Download and recovery](Docs/USER_GUIDE_EN.md#model-downloads) · [RTX 5070 results in Russian](Docs/LOCAL_AI_COMPARISON_RU.md)

## Why

A package manager installs a program but does not set it up. An installer wizard offers options nobody remembers half a year later. And the settings after the install are put together again on every machine. The program takes all of that on itself.

| Section | For the system | Portable |
|---|---|---|
| POWERSHELL 7 | LTS MSI for the whole machine with an explicit `pwsh` PATH option | release ZIP with the Audion profile |
| TERMINAL | Windows Terminal from the Store (or through WinGet) and the Audion settings in every terminal found; the default terminal; Cascadia Nerd Font | the zip of the release in a folder, settings beside it |
| PYTHON | 3.12 is the initial primary version for PATH and `py`. Install 3.13 and 3.14 alongside it in separate folders and choose the primary interpreter explicitly | python.org's full archive with pip |
| IDE | VS Code with settings and grouped extensions, plus bb, Zed, Passenger, Herdr, Orca and T3 Code | VS Code archive with its `data` folder |
| GIT | Git for Windows with every box of its wizard; GitHub CLI with sign-in in the browser; the Audion Git settings, the personal ones left alone | PortableGit in a folder, GitHub CLI beside it |

**AI agents** installs Claude Code, Codex, Grok Build, Antigravity CLI and OpenCode and transfers agent memory and sessions. See the [provider guide in Russian](Docs/LLM_PROVIDERS_RU.md) for documented sign-in methods and API options.

**Local AI** sets up Strata, Basalt, Lemonade, OpenVINO GenAI and llama.cpp and helps choose a data volume and configure clients. **WSL & VM** covers distribution setup, TAR/VHDX import and export, and virtual machine modes.

Windows asks for administrator rights for machine-wide installation and actions such as configuring the Basalt firewall rule. Installers go to `Download` and portable builds to `Portable`. Transfer model files separately and select the device and folder again on the destination PC.
