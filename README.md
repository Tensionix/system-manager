# Audion Dev Manager

<!-- audion:release -->
<p align="center">
  <a href="https://audion.dev/downloads/system-manager"><img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0b6db8?style=flat-square&logo=windows&logoColor=white"></a>
  <a href="https://github.com/Tensionix/system-manager/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/Tensionix/system-manager?style=flat-square&label=release&color=2a7488"></a>
  <a href="https://github.com/Tensionix/system-manager/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/Tensionix/system-manager/total?style=flat-square&label=downloads&color=5fd08a"></a>
  <a href="https://github.com/Tensionix/system-manager/blob/main/LICENSE"><img alt="License" src="https://img.shields.io/github/license/Tensionix/system-manager?style=flat-square&color=5fd08a&logo=apache&logoColor=white&cacheSeconds=3600"></a>
</p>

**Version 2.23.0** · 2026-12-16 · 65.8 MB

- [Direct download](https://dl.audion.dev/system-manager/2.23.0/Audion_Dev_Manager_v2.23.0_Full.zip) — unmetered, no rate limits
- [Project page](https://audion.dev/downloads/system-manager) — every version and how to install
- [GitHub release](https://github.com/Tensionix/system-manager/releases/tag/v2.23.0)

<p align="center"><img src="Docs/screenshot.png" alt="The program window" width="560"></p>

`SHA-256: 6c17b309c25453508f76f4d690dca8fb4d9840bbb5a1ec0d7cce58754936aef5`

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

Audion Dev Manager sets up development tools, IDEs, AI agents, Local AI and WSL on Windows. The installer pages expose the options for each tool and apply profiles and extensions where available.

## First local agent session

[Setup for a new computer and Codex](Docs/LOCAL_AGENT_START_EN.md) covers transfer, BB dependencies, Vision verification, the CLI plan and reviewing text with Inkling.

1. In a portable AI directory read **START.md**, run **Verify.cmd**, then **Dev Manager.cmd**. For a fresh install open Start.exe and choose what to download.
2. In **Scenarios → Local agent** choose your GPU and Models folder. Use **RTX 20–40** to select from local files. When enough memory is available, the wizard suggests Strata Qwen4 at 64K. The fallback is llama.cpp Inkling at 16K. Review the download size.
3. Select Web or BB · Pi. Close BB before profile setup. **Prepare → Servers → Start**. Qwen4 Vision requires the BF16 projector and q4_lite component. Open Web or **BB Local.cmd**. Recreate the profile on the destination computer after moving it.
4. Try ScriptGuard Auto in Web for Basalt Qwen4. Disable the CJK ban when the original characters matter. Review suggested corrections before applying them.

## Scenarios → Portable kit

To prepare for a Windows reinstall or another PC, check individual models or select an engine to check its entire group. Choose for the target GPU. For example, use Basalt and llama.cpp on an RTX 5070, or Strata and llama.cpp on an RTX 4070. Basalt requires SM 12.0.

1. Choose the Models folder containing your weights. The app looks for `Audion Dev Manager\Portable` beside Models, then uses its own Portable folder. You can specify a different Portable folder.
2. Vision includes projectors for llama.cpp and Strata Qwen4. Gemma MTP is available with llama.cpp. The Inkling LoRA profile includes the base weights and adapter. The app copies shared files once.
3. Enter a new folder on a local non-system drive, for example `E:\AI`. The picker appends AI to the selected parent. Check the total size and free space. If files are missing, install the engine or download the weights in Local AI and refresh the plan.
4. Click **Build**. Wait for copying and SHA-256 verification. On the target PC install the NVIDIA driver, run **Verify.cmd**, then **Dev Manager.cmd**. Select the GPU and model under Local AI → Servers. An optional **Qwen4.cmd** is available for Strata Qwen4.

Dev Manager creates an independent copy. Set up accounts, IDEs, chats and MCP registration separately. Strata may request extra files on first use. Verify the original files before updating them.

## Starting

`Start.exe`. The details are in the [user guide](Docs/USER_GUIDE_EN.md).

1. For a new installation open **Scenarios → Local Agent**. Check the engine, destination and download size. Start with one model.
2. For chat open **Local AI → Servers**, select a model, click **Start**, then **Web**. Use **BB LOCAL** to launch BB with Pi.
3. For a one-off Codex task connect [MCP (Russian)](Docs/CODEX_LOCAL_RU.md) and verify the host with `audion_status`.

Use the agent skill (`SKILL.md` in the archive root) or [the scenario guide in Russian](Docs/SCENARIOS_RU.md) to run selected installers in order and set up a Basalt server with a Markdown handoff for client machines.

From the extracted folder, use PowerShell to check hardware, available profiles and MCP registration. These commands do not install anything or load weights.

```powershell
.\App\AudionSystemManager.exe --workspace inventory | Out-String
.\App\AudionSystemManager.exe --workspace catalog | Out-String
.\App\AudionSystemManager.exe --local-ai registration | Out-String
```

## Single-PC workspace

[Inkling 2 Mini on the RTX 5070 (Russian)](Docs/LOCAL_AI_TESTS_RU.md) covers weights, engines, throughput, memory usage and harness tests.

Open **Scenarios → Workspace** and choose a device, one IDE and the agents you need. The star marks the lead agent. Changing the IDE refreshes sign-in options. **No cloud** clears cloud agents. Turn off local inference to skip the engine and weights. Hand off tasks manually.

## Model downloads

Use **Scenarios → Workspace** for a complete profile or **Local AI → Models → Catalog** for individual files and public Hugging Face repositories. Select a non-system drive outside Dev Manager. Repeat the same download in the same folder to resume.

Basalt has native Inkling and Qwen4 packages. Strata and llama.cpp can share the Inkling IQ3_S base. Compare the llama.cpp profiles with and without a single LoRA. [Download and recovery](Docs/USER_GUIDE_EN.md#model-downloads) · [RTX 5070 results in Russian](Docs/LOCAL_AI_COMPARISON_RU.md)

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
