# Audion Dev Manager

[English README](README_EN.md) · [User Guide](USER_GUIDE_EN.md) | [Русский README](README_RU.md) · [Руководство](USER_GUIDE_RU.md)

Audion Dev Manager sets up development tools, IDEs, AI agents, Local AI and WSL on Windows. The installer pages expose the options for each tool and apply profiles and extensions where available.

## Why

A package manager installs a program but does not set it up. An installer wizard offers options nobody remembers half a year later. And the settings after the install are put together again on every machine. The program takes all of that on itself.

| Section | For the system | Portable |
|---|---|---|
| POWERSHELL 7 | LTS MSI for the whole machine with an explicit `pwsh` PATH option | release ZIP with the Audion profile |
| TERMINAL | Windows Terminal from the Store (or through WinGet) and the Audion settings in every terminal found; the default terminal; Cascadia Nerd Font | the zip of the release in a folder, settings beside it |
| PYTHON | 3.12 is the initial primary version for PATH and `py`. Install 3.13 and 3.14 alongside it in separate folders and choose the primary interpreter explicitly | python.org's full archive with pip |
| IDE | VS Code with settings and grouped extensions, plus bb, Zed, Passenger, Herdr, Orca and T3 Code | VS Code archive with its `data` folder |
| GIT | Git for Windows with every box of its wizard; GitHub CLI with sign-in in the browser; the Audion Git settings, the personal ones left alone | PortableGit in a folder, GitHub CLI beside it |

**AI agents** installs Claude Code, Codex, Grok Build, Antigravity CLI and OpenCode and transfers agent memory and sessions. See the [provider guide in Russian](LLM_PROVIDERS_RU.md) for documented sign-in methods and API options.

**Local AI** sets up Strata, Basalt, Lemonade, OpenVINO GenAI and llama.cpp and helps choose a data volume and configure clients. **WSL & VM** covers distribution setup, TAR/VHDX import and export, and virtual machine modes.

Windows asks for administrator rights for machine-wide installation and actions such as configuring the Basalt firewall rule. Downloads go to `Download` and portable builds to `Portable`.

## Starting

`Start.exe`. The details are in the [user guide](USER_GUIDE_EN.md).

Use [the agent skill](../SKILL.md) or [the scenario guide in Russian](SCENARIOS_RU.md) to run selected installers in order and set up a Basalt server with a Markdown handoff for client machines.
