<div align="center">
  <img src="assets/logo.svg" alt="ClaudeManager Logo" width="110" height="110" />
  <h1>◈ ClaudeManager</h1>
  <p><strong>Lightweight, Single-File Cross-Platform VPN Guard &amp; Safe Teardown Manager for Claude Desktop</strong></p>
  <p>
    <a href="https://ghaffariz.github.io/ClaudeManager/">
      <img src="https://img.shields.io/badge/Website-Live%20Landing%20Page-E5AC82?style=flat-square" alt="Live Website" />
    </a>
    <a href="https://github.com/GhaffariZ/ClaudeManager/actions/workflows/release.yml">
      <img src="https://img.shields.io/github/actions/workflow/status/GhaffariZ/ClaudeManager/release.yml?style=flat-square&label=Build%20%26%20Release" alt="Build Status" />
    </a>
    <a href="https://github.com/GhaffariZ/ClaudeManager/releases">
      <img src="https://img.shields.io/github/v/release/GhaffariZ/ClaudeManager?style=flat-square&color=D97757" alt="Latest Release" />
    </a>
    <img src="https://img.shields.io/badge/.NET-10.0-1E1C1A?style=flat-square&logo=dotnet" alt=".NET 10" />
    <img src="https://img.shields.io/badge/RAM-~14%20MB%20Idle-6EE7B7?style=flat-square" alt="Low Memory Footprint" />
    <img src="https://img.shields.io/badge/Platform-Windows%20%7C%20macOS%20%7C%20Linux-D97757?style=flat-square" alt="Cross-Platform" />
    <a href="LICENSE">
      <img src="https://img.shields.io/badge/License-MIT-FAF6F0?style=flat-square" alt="MIT License" />
    </a>
  </p>
  <p>
    <strong><a href="https://ghaffariz.github.io/ClaudeManager/">Visit Landing Page →</a></strong>
    &nbsp;·&nbsp;
    <a href="https://ghaffariz.github.io/ClaudeManager/#quick-start">Quick Start</a>
    &nbsp;·&nbsp;
    <a href="https://ghaffariz.github.io/ClaudeManager/#download">Downloads</a>
    &nbsp;·&nbsp;
    <a href="https://github.com/GhaffariZ/ClaudeManager/releases">GitHub Releases</a>
  </p>
</div>

---

**ClaudeManager** ensures you never accidentally open Claude Desktop on an un-tunneled or restricted IP — and never disconnect your VPN while a hidden Claude process or background VM service is still running.

Built with **.NET 10** and **Spectre.Console**, the interactive arrow-key terminal menu, live Watch Guard dashboard, and scriptable CLI all ship inside **one tiny standalone single-file executable** per OS (~14 MB idle memory).

---

## Screenshots

<p align="center">
  <img src="assets/screenshots/dashboard-menu.png" alt="ClaudeManager Interactive Menu &amp; Bento Dashboard" width="820" />
</p>

<table>
  <tr>
    <td align="center" width="50%">
      <strong>Safe Launch (VPN Verified)</strong><br/>
      <img src="assets/screenshots/safe-launch.png" alt="Safe Launch" width="100%" />
    </td>
    <td align="center" width="50%">
      <strong>Full Teardown (Safe for VPN Off)</strong><br/>
      <img src="assets/screenshots/safe-teardown.png" alt="Safe Teardown" width="100%" />
    </td>
  </tr>
  <tr>
    <td colspan="2" align="center">
      <strong>Fail-Closed Block (Restricted Country / No VPN)</strong><br/>
      <img src="assets/screenshots/fail-closed.png" alt="Fail-Closed Country Block" width="680" />
    </td>
  </tr>
</table>

---

## Key Safety Guarantees

- **Strict Fail-Closed Launch Gate:**
  - Checks active OS VPN tunnel adapters and system proxy state (ignoring hypervisor/virtual noise such as WSL, Hyper-V, VMware, Docker, and idle macOS `utun` interfaces).
  - Queries **`https://lite.ipcheck.ing/json`** as the primary Geo-IP provider, falling back to **Cloudflare Trace**, **`ipwho.is`**, and **`api.country.is`** (with consensus enforcement) *only* if `ipcheck.ing` is unreachable.
  - Runs an **IPv6 leak probe** to catch public IPv6 traffic bypassing an IPv4-only VPN.
  - **Never** sends any probe or packet to `claude.ai` or `api.anthropic.com` prior to verification.
- **Job-Aware Safe Teardown (`Safe Close`):**
  - Checks active downloads (`downloads-under-way`), recent session/log writes (`local-agent-mode-sessions`, `claude-code-sessions`, `main.log`, `cowork_vm_node.log`), active child tool/SSH/VM processes, and `ESTABLISHED` TCP streams + CPU/I/O deltas before closing.
  - If Claude appears busy, pauses with **Wait & Check Again**, **Force Close Anyway**, or **Cancel**.
  - Performs graceful shutdown → full process-tree cleanup → OS background service shutdown (`CoworkVMService` on Windows, `LaunchAgents` on macOS, `systemd --user` on Linux) → **post-teardown verification** before displaying **`SAFE TO TURN OFF VPN`**.
- **Live Watch Guard:**
  - Optional background monitor with System Tray icon that automatically shuts down Claude + background services if your VPN drops or switches to a blocked country mid-session.
- **Boot Startup Hardening:**
  - One-click option to switch Windows `CoworkVMService` from `Auto-Start` to `Manual` startup (or unload macOS/Linux user agents) so Claude never starts in the background at boot before your VPN connects.

---

## Supported Platforms & Claude Desktop Targets

| OS | App Discovery & Launch | Background Services Cleaned | Active-Job & Network Probes |
| :--- | :--- | :--- | :--- |
| **Windows** | MSIX (`Claude_pzs8sxrjxfjjc!Claude` / `claude-desktop.exe`) & standalone `.exe` | `CoworkVMService` (`cowork-svc.exe`) + `\\.\pipe\cowork-vm-service` | Win32 Toolhelp tree, `GetExtendedTcpTable`, `GetProcessIoCounters`, HKCU proxy |
| **macOS** | `/Applications/Claude.app` (`com.anthropic.claudefordesktop`) | User `LaunchAgents` (`*claude*`, `*anthropic*`, `*cowork*`) | `scutil --nwi`, `scutil --proxy`, `ps`, `lsof`, `Application Support/Claude` |
| **Linux** | `/usr/bin/claude-desktop`, `/usr/lib/claude-desktop/`, custom `AppImage` | `systemd --user` units (`*claude*`, `*cowork*`) | `/proc/<pid>/stat`, `/proc/<pid>/io`, `/proc/net/tcp*`, `gsettings` / env proxy |

---

## Quick Start

### Interactive Terminal Menu (Zero-Memorization)
Download the single-file executable for your OS from [Releases](https://github.com/GhaffariZ/ClaudeManager/releases) and run **`ClaudeManager.exe`** (or `./ClaudeManager` on macOS/Linux) with no arguments to open the interactive arrow-key menu:
- Live colored status cards (VPN adapter, `ipcheck.ing` Geo-IP, IPv6 leak check, Claude processes, `CoworkVMService`, active work)
- Arrow-key actions for **Open Claude Safely**, **Safe Close for VPN Off**, **Watch Guard**, **Fix Boot Auto-Start**, **Check & Install Updates**, and **Settings**

### CLI Subcommands (Same Single File)

```bash
# Check VPN, ipcheck.ing Geo-IP, IPv6 leak status, and running Claude processes/services
ClaudeManager status

# Verify safety and launch Claude Desktop (exits 1 if blocked)
ClaudeManager open

# Check for active Claude jobs, close cleanly, stop services, and verify safe for VPN off
ClaudeManager close
ClaudeManager close --force

# Continuously guard an active session and auto-close if VPN drops
ClaudeManager watch

# Switch CoworkVMService startup to Manual (prompts UAC on Windows)
ClaudeManager harden-service

# Check GitHub Releases & update ClaudeManager itself (verifies SHA256SUMS.txt)
ClaudeManager update --check
ClaudeManager update --yes

# View or initialize config.json
ClaudeManager config show
ClaudeManager config path
```

Exit codes for scripting:
- `0` — Safe / Success
- `1` — Blocked / Unsafe network state
- `2` — Close paused/cancelled due to active Claude jobs
- `3` — Error / incomplete teardown

---

## Configuration

Config is automatically created on first run at:
- **Windows:** `%APPDATA%\ClaudeManager\config.json`
- **macOS:** `~/Library/Application Support/ClaudeManager/config.json`
- **Linux:** `~/.config/ClaudeManager/config.json`

Override the path anytime via `CLAUDEMGR_CONFIG` or `--config <path>`.

```json
{
  "CountryPolicy": {
    "Mode": "Blocklist",
    "BlockedCountries": ["IR", "RU", "BY", "KP", "CU", "SY", "CN", "HK", "MO"],
    "AllowedCountries": []
  },
  "NetworkPolicy": {
    "GeoStrategy": "PrimaryFirstWithFallback",
    "RequireAdapterOrProxy": true,
    "AllowProxyOnlyMode": true,
    "CheckIpv6Leak": true,
    "FallbackMinConsensus": 2,
    "HttpTimeoutMs": 3500
  }
}
```

---

## Building From Source

Requires **.NET 10 SDK**:

```bash
git clone https://github.com/GhaffariZ/ClaudeManager.git
cd ClaudeManager

dotnet test ClaudeManager.slnx -c Release

# Windows single-file
dotnet publish src/ClaudeManager/ClaudeManager.csproj -c Release -r win-x64 --self-contained false -o publish/win-x64

# macOS single-file (Apple Silicon)
dotnet publish src/ClaudeManager/ClaudeManager.csproj -c Release -r osx-arm64 --self-contained false -o publish/osx-arm64

# Linux single-file
dotnet publish src/ClaudeManager/ClaudeManager.csproj -c Release -r linux-x64 --self-contained false -o publish/linux-x64
```
