export type OsKey = "windows" | "macos" | "linux"
export type ScreenKey = "dashboard" | "launch" | "teardown" | "blocked"
export type GateSimKey = "ready" | "drop" | "blocked"

export const RELEASE_TAG = "v1.3.2"
export const REPO_URL = "https://github.com/GhaffariZ/ClaudeManager"
export const RELEASE_BASE = `${REPO_URL}/releases/download/${RELEASE_TAG}`
export const RELEASE_PAGE = `${REPO_URL}/releases/tag/${RELEASE_TAG}`

export function assetUrl(path: string): string {
  const prefix = process.env.NEXT_PUBLIC_BASE_PATH ?? ""
  return `${prefix}${path}`
}

export function detectClientOs(): OsKey {
  if (typeof window === "undefined") return "windows"
  const nav = window.navigator as Navigator & {
    userAgentData?: { platform?: string }
  }
  const raw = (nav.userAgentData?.platform ?? nav.platform ?? nav.userAgent ?? "").toLowerCase()
  if (raw.includes("mac")) return "macos"
  if (raw.includes("linux") && !raw.includes("android")) return "linux"
  return "windows"
}

export const HERO_SCENARIOS: Record<
  GateSimKey,
  {
    label: string
    status: string
    tone: "ok" | "warn" | "bad"
    summary: string
    lines: { key: string; value: string; tone?: "ok" | "warn" | "bad" }[]
    command: string
    outcome: string
  }
> = {
  ready: {
    label: "Safe launch",
    status: "READY",
    tone: "ok",
    summary: "Verified NL exit via ipcheck.ing with zero active leaks",
    command: "ClaudeManager open",
    lines: [
      { key: "Tunnel", value: "WireGuard adapter active", tone: "ok" },
      { key: "Geo-IP", value: "NL · 203.0.113.7 (ipcheck.ing)", tone: "ok" },
      { key: "IPv6", value: "Clean · no public leak", tone: "ok" },
      { key: "Service", value: "CoworkVMService stopped · 0 procs", tone: "ok" },
    ],
    outcome: "Gate passed · Launching Claude Desktop",
  },
  drop: {
    label: "Drop teardown",
    status: "WATCH GUARD",
    tone: "warn",
    summary: "VPN tunnel dropped mid-session during 5s heartbeat poll",
    command: "ClaudeManager watch",
    lines: [
      { key: "Trigger", value: "Tunnel lost (2-strike confirmed)", tone: "bad" },
      { key: "Processes", value: "Stopped claude-desktop tree", tone: "warn" },
      { key: "VM service", value: "CoworkVMService stopped (SCM)", tone: "warn" },
      { key: "Post-check", value: "0 processes · pipe closed", tone: "ok" },
    ],
    outcome: "Safe to turn off VPN",
  },
  blocked: {
    label: "Fail closed",
    status: "BLOCKED",
    tone: "bad",
    summary: "Exit resolved to restricted region or exposed IPv6 route",
    command: "ClaudeManager open",
    lines: [
      { key: "Tunnel", value: "Proxy/adapter missing", tone: "bad" },
      { key: "Geo-IP", value: "Fallback consensus (2/3 match) flagged", tone: "bad" },
      { key: "IPv6", value: "Mismatched route blocked before launch", tone: "bad" },
      { key: "Outbound", value: "0 packets sent to Anthropic", tone: "ok" },
    ],
    outcome: "Exit 1 · Claude Desktop not started",
  },
}

export const QUICK_START: Record<
  OsKey,
  {
    label: string
    downloadHref: string
    ctaLabel: string
    steps: {
      id: string
      step: string
      title: string
      description: string
      shell: string
      command: string
      result: string
    }[]
  }
> = {
  windows: {
    label: "Windows",
    downloadHref: `${RELEASE_BASE}/ClaudeManager-win-x64.exe`,
    ctaLabel: "Download for Windows",
    steps: [
      {
        id: "qs-win-1",
        step: "01",
        title: "Download single executable",
        description: "Fetch the standalone Windows x64 binary directly from GitHub Releases.",
        shell: "powershell",
        command: `irm ${RELEASE_BASE}/ClaudeManager-win-x64.exe -OutFile ClaudeManager.exe`,
        result: "Saved ClaudeManager.exe (~14 MB idle runtime)",
      },
      {
        id: "qs-win-2",
        step: "02",
        title: "Launch arrow-key menu",
        description: "Run without flags for live tunnel, Geo-IP, IPv6, and CoworkVMService status.",
        shell: "powershell",
        command: ".\\ClaudeManager.exe",
        result: "Interactive 7-action menu with live status cards",
      },
      {
        id: "qs-win-3",
        step: "03",
        title: "Run launch gate or Safe Close",
        description: "Scriptable subcommands enforce fail-closed launch and verified teardown.",
        shell: "powershell",
        command: ".\\ClaudeManager.exe open",
        result: "Exits 0 only after tunnel, Geo-IP, and IPv6 pass",
      },
    ],
  },
  macos: {
    label: "macOS",
    downloadHref: `${RELEASE_BASE}/ClaudeManager-macos-arm64.tar.gz`,
    ctaLabel: "Download for macOS",
    steps: [
      {
        id: "qs-mac-1",
        step: "01",
        title: "Download and unpack",
        description: "Pull the Apple Silicon archive (or macos-x64 for Intel Macs) and extract.",
        shell: "zsh",
        command: `curl -fsSLO ${RELEASE_BASE}/ClaudeManager-macos-arm64.tar.gz && tar -xzf ClaudeManager-macos-arm64.tar.gz`,
        result: "Extracted ClaudeManager binary",
      },
      {
        id: "qs-mac-2",
        step: "02",
        title: "Open terminal menu",
        description: "Inspect scutil network interfaces, LaunchAgents, and active Claude processes.",
        shell: "zsh",
        command: "./ClaudeManager",
        result: "Arrow-key menu with macOS LaunchAgent controls",
      },
      {
        id: "qs-mac-3",
        step: "03",
        title: "Open Claude.app safely",
        description: "Launches Claude Desktop by bundle ID only once the gate verifies clean.",
        shell: "zsh",
        command: "./ClaudeManager open",
        result: "Gate passed · Claude.app launched",
      },
    ],
  },
  linux: {
    label: "Linux",
    downloadHref: `${RELEASE_BASE}/ClaudeManager-linux-x64.tar.gz`,
    ctaLabel: "Download for Linux",
    steps: [
      {
        id: "qs-lin-1",
        step: "01",
        title: "Download and unpack",
        description: "Pull the self-contained Linux x64 archive with no runtime prerequisite.",
        shell: "bash",
        command: `curl -fsSLO ${RELEASE_BASE}/ClaudeManager-linux-x64.tar.gz && tar -xzf ClaudeManager-linux-x64.tar.gz`,
        result: "Extracted ClaudeManager binary (~14 MB idle)",
      },
      {
        id: "qs-lin-2",
        step: "02",
        title: "Open terminal menu",
        description: "View /proc sockets, proxy configuration, and systemd --user Claude units.",
        shell: "bash",
        command: "./ClaudeManager",
        result: "Arrow-key menu with systemd --user management",
      },
      {
        id: "qs-lin-3",
        step: "03",
        title: "Guard launch and teardown",
        description: "Supports /usr/bin installs, /usr/lib, and custom AppImage targets.",
        shell: "bash",
        command: "./ClaudeManager open",
        result: "Gate passed · claude-desktop launched",
      },
    ],
  },
}

export const SCREENS: Record<
  ScreenKey,
  {
    num: string
    label: string
    status: string
    tone: "ok" | "bad"
    src: string
    width: number
    height: number
    alt: string
    caption: string
  }
> = {
  dashboard: {
    num: "01",
    label: "Interactive menu",
    status: "READY",
    tone: "ok",
    src: "/assets/screenshots/dashboard-menu.png",
    width: 1331,
    height: 818,
    alt: "ClaudeManager interactive arrow-key terminal menu showing Network & Geo-IP and Claude & Guard status panels",
    caption: "Live Network & Geo-IP panels paired with seven arrow-key actions, active work detection, and boot auto-start status",
  },
  launch: {
    num: "02",
    label: "Safe launch gate",
    status: "LAUNCHED",
    tone: "ok",
    src: "/assets/screenshots/safe-launch.png",
    width: 1331,
    height: 638,
    alt: "ClaudeManager Safe Launch confirmation screen after verifying VPN tunnel, ipcheck.ing Geo-IP, and IPv6",
    caption: "Verified tunnel adapter, primary ipcheck.ing country exit, and clean IPv6 route prior to launching Claude Desktop",
  },
  teardown: {
    num: "03",
    label: "Full teardown",
    status: "SAFE TO TURN OFF VPN",
    tone: "ok",
    src: "/assets/screenshots/safe-teardown.png",
    width: 1331,
    height: 668,
    alt: "ClaudeManager Safe Teardown verification confirming zero remaining processes and stopped CoworkVMService",
    caption: "Pre-close active job scan, graceful process-tree termination, CoworkVMService shutdown, and zero-process verification",
  },
  blocked: {
    num: "04",
    label: "Fail-closed block",
    status: "BLOCKED",
    tone: "bad",
    src: "/assets/screenshots/fail-closed.png",
    width: 1331,
    height: 758,
    alt: "ClaudeManager Fail-Closed Block screen preventing Claude launch due to restricted country or missing VPN",
    caption: "Strict fail-closed protection blocking launch before any packet reaches Anthropic when tunnel or country policy fails",
  },
}

export const FAILURE_MODES = [
  {
    id: "01",
    without: "Claude opens while the VPN is disconnected or routed through a blocked region",
    withGuard: "Fail-closed gate blocks start until adapter, Geo-IP, and country policy pass",
  },
  {
    id: "02",
    without: "The VPN drops mid-session while Claude keeps active sockets open",
    withGuard: "Watch Guard polls every 5s and tears down Claude the moment a drop confirms",
  },
  {
    id: "03",
    without: "Public IPv6 traffic bypasses an IPv4-only VPN adapter unnoticed",
    withGuard: "Dual-stack IPv6 probe detects exposed exits or IPv4/IPv6 country mismatches",
  },
  {
    id: "04",
    without: "Closing the desktop window leaves CoworkVMService alive in the background",
    withGuard: "Safe Close stops the entire process tree and VM service, then verifies 0 left",
  },
  {
    id: "05",
    without: "Force-killing Claude interrupts active file downloads or agent sessions",
    withGuard: "Job-aware scanner checks downloads, session logs, child PIDs, and TCP first",
  },
  {
    id: "06",
    without: "Background services auto-start on OS boot before the VPN connects",
    withGuard: "Boot hardening switches CoworkVMService to Manual cleanly across platforms",
  },
] as const

export const EXIT_CODES = [
  { code: "0", meaning: "Safe / verified success", tone: "ok" as const },
  { code: "1", meaning: "Blocked / unsafe network state", tone: "bad" as const },
  { code: "2", meaning: "Close paused by active Claude jobs", tone: "warn" as const },
  { code: "3", meaning: "Error / incomplete teardown", tone: "muted" as const },
]

export const CLI_SNIPPET = `# Check VPN adapter, ipcheck.ing Geo-IP, IPv6 leak & processes
ClaudeManager status

# Verify launch gate and open Claude Desktop (exits 1 if unsafe)
ClaudeManager open

# Job-aware Safe Close & VM service cleanup (exits 2 if busy)
ClaudeManager close
ClaudeManager close --force

# Live 5s Watch Guard auto-teardown monitor
ClaudeManager watch

# Switch CoworkVMService startup to Manual (prompts UAC on Windows)
ClaudeManager harden-service

# Check GitHub Releases & self-update binary (SHA-256 verified)
ClaudeManager update --check
ClaudeManager update --yes

# Inspect or locate config.json
ClaudeManager config show
ClaudeManager config path`

export const CONFIG_JSON = `{
  "CountryPolicy": {
    "Mode": "Blocklist",
    "BlockedCountries": [
      "IR", "RU", "BY", "KP", "CU", "SY", "CN", "HK", "MO"
    ],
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
}`
