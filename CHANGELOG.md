# Changelog

## 2.28.0

- Local AI opens Installed with version sources, update actions and separate revision checks for model files. Added component-audit to the workspace CLI and optional audit and refresh views to audion_components.
- The local wizard defaults to the engine alone. Added standalone Pi and a BB profile without plugin changes. Existing explicit bb and web profiles remain available.
- Start the engine interface by default. Launch Dev Manager chat only on request and skip it for benchmarks. Distinguish CLI, ACP and SDK sign-in paths in workspace plans.

## 2.27.0

- Added Programming, Complex tasks, Documents and Vision, and File sorting to the task picker. Glimmer cards explain the different score and Top-1 measurements.
- Added practical and extended local benchmarks, an optional retry on truncation, per-attempt diagnostics and Excel export. The CLI and MCP can run the same suites.
- Included Basalt precision profiles and runtime tables in portable builds. The wizard can now launch each selected engine from the finished kit.

## 2.26.0

- Added six task presets in Local Agent and Servers. They select a model, context, Vision and Web generation defaults without starting a download or a server. The workspace agent catalog exposes both GPU variants.

## 2.25.0

- Muse Glimmer 1.5 30B for RTX cards with 12 GB or more. The wizard recommends one profile using free memory, GPU compatibility and available files. The initial window is 32K. On 12 GB, Auto leaves DFlash 2 off.
- Grouped the wizard, kit and skill model selectors by family and engine. Added selection counts, file sizes and plain-language Glimmer quantization notes.
- Added four pinned Strata GGUFs, two Vision projectors and a matching draft, plus five Basalt variants. Explicit Strata profiles keep other weights in the same folder from changing the launch.
- Added a local benchmark, JSON reports and Glimmer launch profiles, CLI and MCP checks, skill scenarios and portable kit support. Basalt now tests a first Glimmer generation before marking a local launch ready.

## 2.24.0

- Inspect portable engines and managed model files in Local AI → Installed. Track new items during experiments and review individual Recycle Bin plans.
- Compare model file digests across repository revisions and download changes separately. Keep the current profile and protect kit contents.
- Check IDE and engine upgrades, recover failed Basalt Python setup and support Basalt 0.8.0 dependency manifests.
- Expose read-only component inventory over MCP and confirmed maintenance commands in the workspace CLI.

## 2.23.0

- Run Strata Qwen4 35B A3B from Local agent and Servers with the Q8_0 n-gram table and optional BF16 Vision projector. Verify local assets before launch.
- Suggest an RTX 20–40 profile from existing files and available memory. Include first-run guides, BB Local and a checked model inventory in portable kits.
- Add kit-profile, kit-bb and agent-serve to the workspace CLI. Allow disabling automatic PLE placement in RAM for Strata Qwen4.
- Flag unexpected characters in Web, support Basalt Qwen4 ScriptGuard and offer read-only text review with optional local Inkling suggestions.

## 2.22.0

- Add per-request output limits, model-specific reasoning controls and optional JSON object output to Local AI Web chat.
- Keep server controls accessible while scrolling through generation settings.
- Report finish status, available token counts and speed. Keep incomplete replies out of the conversation sent to the model.
- Use the same Web chat with llama.cpp and keep its native Llama Chat available separately.

## 2.21.0

- Show the actual Python PATH and py launcher defaults above the separate installer selector.
- Move Python Nuke to Environment, with an audit, a preview, a WinGet switch and typed confirmation. Offer a separate single-version uninstall.
- Put removal on the left of the action bar with its scope, and installation or update on the right.

## 2.20.0

- Add AI agent removal with separate Codex and Claude Desktop plans, native CLI detection, explicit confirmation and a fresh audit.
- Add an optional Claude Code profile cleanup and a shortcut to chat backup. Include Claude-Data session metadata in discovery.

## 2.19.1

- Protect concurrent edits during AI import and rollback. Separate chat replacement from profile changes and default chat restores to conversations only.
- Report damaged conversation records at export, retain readable prefixes and separate chat outcomes from client diagnostics. Limit viewing to selected transcripts and reuse decrypted data within a viewer session.

## 2.19.0

- Add a local AI backup library, password protection, archive verification, conversation preview and per-chat recovery diagnostics. Keep existing ZIP imports and rollback.

## 2.18.1

- Aligned the Russian and English user guides and quick starts. Clarified Local AI server sessions, terminal chat, IDE API, Codex MCP, model transfers, OpenCode installation and privacy.

## 2.18.0

- Added portable Local AI kits in Scenarios and the agent skill. Select models by checkbox, review space and dependencies, copy installed engines and verify the result with SHA-256.

## 2.17.1

- Fix verification of public downloads. Check the MCP server and helper sources alongside their packaged copies. Private workshop notes are no longer required.
- Add first-run instructions and read-only PowerShell examples to both languages.

## 2.17.0

- Add a soft hover highlight and a single delayed glint to the ribbon and sidebar. Respect the Windows animation setting and remove the extra border under the progress line.
- Improve version contrast in both themes and distinguish blue downloads, amber updates and coral removal actions.

## 2.16.0

- Move F1 Docs and About to the top ribbon, round the main actions and combine the footer into one row. Show operation progress under the top tabs across all pages and keep the operation name and Stop in the footer.
- Prevent a crash when the interface and background version checks request English translations at the same time.

## 2.15.1

- Wait for the Strata Desktop uninstall wizard to finish before checking the Windows registration and executable. Warn users of a separate Strata Terminal to keep shared data.

## 2.15.0

- Add headless and visible Chromium sessions to BB Local and Pi with tabs, forms, history, screenshots, bounded downloads and cleanup on close, shutdown or idle timeout. Retain one-shot requests and migrate verified 2.13–2.14 templates.
- Recognize Strata Desktop's bundled CLI, preserve portable priority and add a single Desktop + CLI card for installation, launch, updates and confirmed uninstall.

## 2.14.0

- Show version status for IDEs and local engines. Check releases at startup or on demand and update the selected component on request. Track Strata Terminal separately from Desktop and match llama.cpp builds to their distribution.
- Offer confirmed Windows uninstallation and scoped removal for managed Herdr App and BB Local Chromium. Preserve shared Playwright installations for other registered Pi profiles.
- Add workspace version diagnostics and removal previews. A changed browser plan requires new confirmation.

## 2.13.0

- Install and test a standalone Chromium Headless Shell with Playwright for a selected BB Local Pi profile. Add the audion_browser tool for page text, one named click and optional Vision screenshots.

## 2.12.0

- Prioritize VS Code, bb, Orca and T3 Code in the IDE sidebar. Detect per-user BB Desktop through its executable.
- Show six recommended BB plugins with live status, source links and individual installation controls. Launch BB Local with its logo from Local AI servers or IDE, select a profile and remember it per computer. Include a scoped BB CLI in generated Pi profiles.

## 2.11.0

- Default to BB with Pi in Local Agent and the Skill. Share a local Pi profile across selected models, configure Memory and Memory Explorer, and disclose BB-wide AI service changes before setup.

## 2.10.0

- Add an RTX-aware local agent wizard, multi-model checkboxes, shared file accounting and a matching Skill workflow. Prepare local Pi or OpenCode client profiles. Add Inkling and Qwen image profiles for the local helper.
- Enable optional Vision for local Basalt and llama.cpp servers. Use dynamic encoding on Basalt, match llama.cpp projectors to Inkling and Gemma, and list the verified Inkling BF16 projector in Models.
- Attach or paste an image in the local Basalt Web chat and export an OpenCode configuration for the running model.

## 2.9.0

- Add 256K, 512K and 1M context options. Support up to 1,048,576 tokens in custom input, server launches, workspace plans and the skill. Keep the 16K default.

## 2.8.0

- Show live Basalt decode and prefill rates, VRAM use, GPU load and temperature in Local AI → Servers. Distinguish current speeds from the last measured values.

## 2.7.0

- Add Local AI → Servers for Basalt, llama.cpp and Strata Terminal. Select local weights, device, context and loopback port, then start, open the chat, copy client settings or stop the running session.

## 2.6.0

- Add a local Codex stdio MCP server, Workspace registration controls and --local-ai diagnostics for six on-demand Basalt and llama.cpp profiles.
- Copy a host-specific PowerShell command for a standalone IDE terminal chat or a loopback-only IDE API without Codex or a vendor agent.
- Require the expected host and one GPU per task. Restrict MCP Vision to the selected model folder's Vision-Inbox. Report the actual context after a short Gemma staging retry.

## 2.5.0

- Build Start.exe with the Dev Manager product name and the version from config/version.json. Verify both executables and the agent skill before packaging.
- Document model storage, resuming interrupted transfers, SHA-256 failures and client response budgets in both user guides. Add download regression tests for invalid ranges, cancellation and partial files.
- Compare Inkling IQ3_S in llama.cpp with and without a single harness adapter. The two profiles share the same verified base file.
- Detect a portable server under Portable/llama.cpp when PATH has no llama-server.exe. Show the selected executable in Workspace and skip duplicate WinGet installation.

## 2.4.0

- Start GPU workspaces with Inkling 2 Mini ISTA-DASLab IQ3_S on Strata. Keep Codex merged weights and optional DFlash 2 available.
- Select a context window starting at 16K in Workspace, Local AI, the Basalt server and the agent form. Keep explicit values in saved profiles.
- Use native Basalt packages for Inkling (DSpark) and Qwen4-35B-A3B (DFlash 2). Include both verified files in the download catalog.

## 2.3.0

Minor release. The single-PC workspace wizard shares its catalog and planner with the CLI and the agent skill. Existing installation, WSL, transfer, Basalt server and LAN/VPN workflows remain available.

- Select a GPU or CPU, IDE, cloud clients and a lead agent. Skip inference entirely on a client.
- Preview pinned Inkling and Qwen4 files, verify SHA-256 and keep models off the system volume.
- Share a per-PC model directory between Workspace and Local AI. Check public Hugging Face sources and download individual GGUF or Basalt files with range resume and SHA-256 verification.
- Launch, probe and stop Strata custom GGUF presets. Accept an explicit Magnitude model ID for manual setups.
- Separate merged weights from standalone LoRA. Generate local client settings without cloud credentials.
- Fix installation order so environment tools and Git precede IDEs and agents.

## 2.2.0

- Scenarios runs selected workstation installers in sequence. The Basalt setup checks the GPU and data volume, prepares the selected model, starts a persistent server, verifies inference, and exports client instructions for an agent.
- A private LAN or VPN client can use the keyed inference API through an allowlisted address. Basalt's dashboard stays on the server. Startup at Windows sign-in is optional.
- Local AI adds Flash-Next IQ2_XS and IQ3_S for Strata, Qwen3.6-35B-A3B, and the Basalt Flash-Next UD-IQ1_S and Qwen3.8-27B packs.
- Scenarios explains supported sign-in, API billing and access terms for GPT, Claude, Antigravity, Grok, Kimi, GLM and DeepSeek.

## 2.1.1

- The IDE sidebar and Local AI cards show official product icons in both themes.

## 2.1.0

- The expanded sidebar leaves room for both versions and the installation icon. The journal docks on the right on wide windows and below the page on smaller windows.
- WSL adds Linux accounts, package options, and a host configuration preset. Distribution setup and recovery use the selected workspace on the data drive. VHDX export stops the selected distribution before copying its disk.
- AI transfer imports compatible data from older manifests and merges Markdown memory indexes. Imports retain a preview and a rollback journal.

## 2.0.0 — Audion Dev Manager

- The top ribbon selects Environment, IDE, AI agents, Local AI and WSL & VM. The product sidebar can collapse to icons.
- Python 3.12 is the initial primary interpreter. Python 3.13 and 3.14 install side by side. The Environment section displays the primary Python selection and the PowerShell PATH option. System PowerShell uses the LTS MSI channel.
- IDE adds verified downloads for bb, Zed, Passenger, Herdr Desktop, Orca and T3 Code. The VS Code extension picker shows AI agents first and separates the three preset groups.
- AI agents adds selective memory and session transfer with ZIP export, format 3 import, previews and rollback journals.
- Local AI adds Strata and Basalt, data-volume selection, and OpenAI-compatible API checks. Lemonade, OpenVINO GenAI and llama.cpp have basic setup actions.
- WSL & VM adds the engine, distribution tools, shell presets and Windows hypervisor controls.

## 1.3.0 — The author's settings by a box; Python 3.12, 3.13 and 3.14; what goes into VS Code is chosen in a window; Kilo Code; pages in two columns

- **The pages** are in two columns with a line between them, so a wide window is no longer half empty: on the left what there is (the state), on the right what to do with it (the install options; for a portable build its folder and the new UNPACKING card with its buttons). AI CLI puts its agents left and right by turns, ABOUT the program on the left and the settings, keys and licence on the right. The mode switch is one frame of two buttons at the top left rather than two halves over the columns, so neither column reads as a mode: both are the mode chosen. Narrower than about 1100 points the page is one column again.
- **The new Audion logo** from Audion Design in ABOUT, for the dark and the light theme.
- **VS CODE.** What goes in with VS Code is chosen in a window of its own, opened before INSTALL, REINSTALL and UNPACK: the author's settings (with ripgrep for Todo Tree) and every extension of the three lists, a tick each, by sections, with ALL, BY THE LISTS and CLEAR ALL and a count of what is ticked and what is installed already. Its button below starts the install; CANCEL starts nothing and changes nothing. The same window opens before EXTENSIONS ONLY (without the settings) and by CHOOSE EXTENSIONS on the page (SAVE). Instead of a chip for every extension the card of the install has the box of the author's settings and CHOOSE EXTENSIONS beside the count of what is ticked. The command line installs by the ticks kept, without the window.
- **VS CODE.** Kilo Code (`kilocode.Kilo-Code`) among the AI agents, ticked by default with Claude and Codex: an open-source agent that takes the models of many providers by an API key or through the Kilo gateway; the Codex and Grok subscriptions connect to it officially. A Claude subscription is not to be connected to it: Anthropic does not allow working by it through third-party agents and bans the account for it — Claude in Kilo Code goes by an API key only.
- **The author's settings, page by page.** POWERSHELL 7, TERMINAL and GIT have the box **Author's settings**, ticked by default, as VS Code has it in its window: ticked, the program goes in with the Audion settings (the profile of PowerShell is now put at every install and unpacking too; the terminal installed for the system gets them only while the box is ticked); unticked, it goes in clean, with its own defaults, and what is on the machine is left alone. The command line follows the same ticks.
- **PYTHON** is a section of three versions — 3.12, 3.13 and 3.14 — chosen under its title. Every version has its own folder (`C:\Python312`, `C:\Python313`, `C:\Python314`; portable `Portable\Python`, `Portable\Python313`, `Portable\Python314`), its own installer and archive and its own latest version at python.org; they stand side by side and `py -3.N` picks one. 3.12 stays the default and keeps its folders and settings.
- **PYTHON.** The install puts a copy of python.exe beside it as python3.exe. The Store stubs python.exe and python3.exe are the aliases of App Installer and come back with every update of it; python3 then opened the Store with the newest Python. Now python3, like python, is answered by the real Python, whose folder stands earlier in PATH. The page shows which python3 answers and whether the stubs are shadowed.
- **The window.** The questions of the program (a folder to the Recycle Bin, a sign-out) carry the name of the program in their title.

## 1.2.0 — Antigravity CLI; C#, Avalonia, JavaScript and Rust in VS Code

- **AI CLI.** Antigravity CLI (`agy`, Google's agent that succeeded Gemini CLI) as the last agent: installed by Google's installer, updated by `agy update` (it also updates itself), its version against the latest of Google's manifest. It signs in at its first start in the browser and keeps the sign-in in the Windows Credential Manager, so the program does not check it; sign out is `/logout` in `agy` itself. Not ticked for the button below by default and not counted in the summary on top until it is installed. The cache of latest versions counts as fresh only when it holds an answer for every source, so an agent added by an update of the program gets its latest version at once.
- **VS CODE.** The core list (`Presets\VSCode\extensions.txt`) gains C# and Avalonia for VSCode — the windows of the programs are on Avalonia, their code and `.axaml` — ESLint for JavaScript and TypeScript, and rust-analyzer for Rust. The optional list gains C# Dev Kit, CodeLLDB, Even Better TOML, Live Preview and Pretty TypeScript Errors. Every one of them was checked against the Marketplace before it went into a list.
- **VS CODE.** Gemini Code Assist is no longer in the list of AI agents: since June 2026 it answers only with an organisation's Code Assist licence. The AI agents are Claude and Codex by default and Grok by request.

## 1.1.0 — Git, GitHub CLI and AI CLI

- **The window.** Six sections on top, each switch with the line of its state (the light of the version and the mark of the mode); the name and version of the program are in the title bar and in ABOUT. The font size is in ABOUT, the SETTINGS card; the language and theme stay on top. Ctrl+1 … Ctrl+6 for the sections, Ctrl+7 and Ctrl+8 for DOWNLOADS and ABOUT.
- **GIT.** Git for Windows from the GitHub release with every box of its wizard (PATH, editor, branch, line endings, Git Credential Manager, certificates, cache, symbolic links, Explorer menu, Git LFS, associations, the Git Bash profile of Windows Terminal, a desktop shortcut), each passed as its own key of the installer; the download is checked against the digest of the release. Portable: PortableGit unpacking itself into the folder. The Audion Git settings (`Presets\Git\gitconfig`) are set key by key in the global settings, the name, e-mail and sign-in stay; the page shows the value in force beside each key.
- **GitHub CLI.** In the GIT section: the MSI for the system or the zip beside PortableGit, checked against the checksums of the release; SIGN IN by `gh auth login --web` in a console window of its own, SIGN OUT.
- **AI CLI.** Claude Code, Codex and Grok Build: installed and updated by their authors' installers, the version against the latest, SIGN IN (OAuth in the browser by the CLI's own command), SIGN OUT, START. The folder of a CLI is added to the user PATH when its installer did not do it. Whether a CLI is signed in is seen only by its sign-in file being there; the file is never read.
- **TERMINAL.** The default terminal of Windows 11 (Windows Terminal, the Windows console or let Windows decide). Cascadia Code and Cascadia Mono with NF and PL from GitHub for the user; a face Windows has already is skipped, and so are the same files. TAKE FROM THE MACHINE makes the settings of this machine's terminal the preset.
- **VS CODE.** The keys and snippets of the preset go along with the settings; TAKE FROM THE MACHINE takes the settings, keys and snippets (without the machine's path of ripgrep); UPDATE EXTENSIONS updates every extension now.
- **POWERSHELL 7.** The Audion profile (`Presets\PowerShell`): UTF-8 console, PSReadLine suggestions from the history as a list, history search with the arrows; carried over with the previous one set aside, or taken from the machine.
- **Command line.** `--run git` and `--run gh`, `--run ai`; `--state` and `--latest` also show Git, GitHub CLI and the AI CLIs. The whole command line is read before anything runs: an unknown option, a mode other than system or portable, an option twice or without its value answer 2.
- **Portable updates** are a chain of renames on one disk, undone on any failure: the previous build stays whole with the owner's data (Python's packages and commands, VS Code's data, Terminal's settings). The stage beside has a name of its own, so a folder beside is never taken for it.
- **Downloads** are checked before use too, not only when downloaded: against the published SHA-256, else against the sum written down at the download; a file that does not match is downloaded again, and without the network a file changed since its download is refused.
- **Results.** A failed pip, extension or Git key ends the operation as failed, with what failed; "already the latest" is said only after pip succeeded. Git settings reach git as separate arguments (a path ending in a backslash stays as it is) and are read back. A backup of settings is never written over, and none is made when the latest one holds the same.

## 1.0.0 — four sections, two modes each

The first release: one window for PowerShell 7, Windows Terminal, Python 3.12 and VS Code.

- **The window.** One row on top: the program, the four sections (each in its colour, with the light of its version and the mark of its mode), the language, theme and font. A page per section with two modes, FOR THE SYSTEM and PORTABLE. At the bottom: the journal under a splitter that shares the height with the page (the height is remembered), DOWNLOADS and ABOUT, and the two main buttons DOWNLOAD and INSTALL / UNPACK / UPDATE for the section chosen on top.
- **POWERSHELL 7.** The MSI of the GitHub release with the options WinGet does not give: Explorer menus, PATH, the event log manifest, Microsoft Update; remoting and telemetry follow what the installer recorded. The current options are read from `InstallerProperties`; the same version gets its options added (REINSTALL=ALL). The download is checked against the release's `hashes.sha256`. Portable: the zip in a folder.
- **TERMINAL.** Windows Terminal from the Store, installed or updated through WinGet when it is missing or old; the Audion settings (`Presets\Terminal\settings.json`) into every terminal found, the previous ones set aside with the date in the name. Portable: the zip of the release with `.portable`, its settings in `settings\` beside it, kept on an update.
- **PYTHON 3.12.** The python.org installer for all users into `C:\Python312` with the keys of the kit as chips; the Store stubs removed; which python answers in a console; pip of every Python the py launcher knows. The latest 3.12 is the newest one with a Windows installer (after 3.12.10 python.org releases 3.12 as sources only). Portable: python.org's full archive with pip; an update keeps `Lib\site-packages` and `Scripts`.
- **VS CODE.** The installer for the machine or into the profile with every box of the wizard as a chip; the Audion settings with ripgrep for Todo Tree; the extensions of the three lists, each a chip, shown by their sections with the comments of the lists as tips. Portable: the archive with `data\`, which an update does not touch. The download is checked against the SHA-256 of the update service. Extensions already installed are not downloaded again.
- **DOWNLOADS.** What lies in `Download`, with removal to the Recycle Bin. The newest file of each kind is taken while it is the latest; an older one makes the install download the latest first (and is taken when there is no network); the previous one of the same kind goes when a new one is downloaded. Nothing is downloaded when nothing is to be installed (the latest version with the chosen options is there).
- **Rights.** The program runs as the user. An install for the whole machine starts its installer with the runas verb: Windows asks UAC exactly then and only for it.
- **Safety of folders.** A portable build goes only into an empty folder or the folder of the same program; it is unpacked beside it first, so a broken archive never leaves the folder half-replaced; names leading out of the folder are refused.
- **Command line** for checks and runs without a window: `--state`, `--latest`, `--run <section> <download|install> [--mode system|portable] [--force]`.
