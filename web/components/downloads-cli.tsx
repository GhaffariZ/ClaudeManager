"use client"

import * as React from "react"
import { Download, FileCheck2, Laptop } from "lucide-react"
import { Button } from "@/components/ui/button"
import { Card } from "@/components/ui/card"
import { CopyButton } from "@/components/copy-button"
import { Reveal, StaggerGroup, StaggerItem } from "@/components/motion-primitives"
import {
  CLI_SNIPPET,
  CONFIG_JSON,
  RELEASE_BASE,
  RELEASE_PAGE,
  RELEASE_TAG,
  type OsKey,
} from "@/lib/data"
import { useDetectedOs, useIsClient } from "@/lib/use-client-env"

const PLATFORMS: {
  key: OsKey
  title: string
  subtitle: string
  description: string
  details: string[]
  primaryLabel: string
  primaryHref: string
  secondaryLabel: string
  secondaryHref: string
}[] = [
  {
    key: "windows",
    title: "Windows x64",
    subtitle: "win-x64 · single .exe / .zip",
    description:
      "Targets MSIX Store (Claude_pzs8sxrjxfjjc!Claude) and standalone claude-desktop.exe. Controls CoworkVMService via SCM and UAC elevation.",
    details: [
      "Win32 Toolhelp process tree",
      "GetExtendedTcpTable + I/O deltas",
      "HKCU proxy + virtual adapter filter",
    ],
    primaryLabel: "Download .exe",
    primaryHref: `${RELEASE_BASE}/ClaudeManager-win-x64.exe`,
    secondaryLabel: ".zip archive",
    secondaryHref: `${RELEASE_BASE}/ClaudeManager-win-x64.zip`,
  },
  {
    key: "macos",
    title: "macOS",
    subtitle: "arm64 · x64 (.tar.gz)",
    description:
      "Detects /Applications/Claude.app by bundle identifier, unloads matching user LaunchAgents, and ignores idle macOS utun interfaces.",
    details: [
      "scutil --nwi & proxy inspection",
      "ps + lsof active session probes",
      "Application Support/Claude scan",
    ],
    primaryLabel: "Apple Silicon (arm64)",
    primaryHref: `${RELEASE_BASE}/ClaudeManager-macos-arm64.tar.gz`,
    secondaryLabel: "Intel (x64)",
    secondaryHref: `${RELEASE_BASE}/ClaudeManager-macos-x64.tar.gz`,
  },
  {
    key: "linux",
    title: "Linux x64",
    subtitle: "linux-x64 (.tar.gz)",
    description:
      "Finds /usr/bin/claude-desktop, /usr/lib/claude-desktop, or AppImage installs and cleans systemd --user units.",
    details: [
      "/proc/<pid>/stat & io activity",
      "/proc/net/tcp* active streams",
      "gsettings + env proxy rules",
    ],
    primaryLabel: "Download .tar.gz",
    primaryHref: `${RELEASE_BASE}/ClaudeManager-linux-x64.tar.gz`,
    secondaryLabel: "Release notes",
    secondaryHref: RELEASE_PAGE,
  },
]

export function DownloadsAndCliSection() {
  const isClient = useIsClient()
  const clientOs = useDetectedOs()
  const detectedOs = isClient ? clientOs : null

  return (
    <>
      <section
        id="download"
        className="mx-auto max-w-[1200px] pt-16 pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6 md:pt-28"
      >
        <Reveal>
          <div className="grid grid-cols-1 items-end gap-4 md:grid-cols-[1.2fr_0.8fr]">
            <div>
              <p className="font-mono text-xs text-[var(--cm-accent)]">
                Releases · {RELEASE_TAG}
              </p>
              <h2 className="mt-2 text-[28px] leading-[1.12] font-medium tracking-[-0.025em] text-foreground md:text-[36px]">
                One codebase across every desktop OS
              </h2>
            </div>
            <p className="text-sm leading-relaxed text-[var(--cm-secondary)] md:justify-self-end md:max-w-sm">
              Self-contained single-file executables built cleanly in GitHub Actions across Windows, macOS, and Linux.
            </p>
          </div>
        </Reveal>

        <StaggerGroup className="mt-8 grid grid-cols-1 gap-4 lg:grid-cols-3">
          {PLATFORMS.map((p) => {
            const isDetected = detectedOs === p.key
            return (
              <StaggerItem key={p.key}>
                <Card
                  className="flex h-full flex-col justify-between gap-6 border bg-card p-6 shadow-none ring-0 transition-colors duration-150"
                  style={{
                    borderColor: isDetected ? "var(--cm-accent)" : "var(--border)",
                  }}
                >
                  <div>
                    <div className="flex items-center justify-between gap-2">
                      <span className="inline-flex items-center gap-2 font-mono text-xs text-muted-foreground">
                        <Laptop className="size-4" strokeWidth={1.5} aria-hidden="true" />
                        {p.subtitle}
                      </span>
                      {isDetected && (
                        <span className="font-mono text-xs font-medium text-[var(--cm-accent)]">
                          Detected OS
                        </span>
                      )}
                    </div>

                    <h3 className="mt-4 text-lg font-medium text-foreground">
                      {p.title}
                    </h3>
                    <p className="mt-2 text-sm leading-relaxed text-[var(--cm-secondary)]">
                      {p.description}
                    </p>

                    <ul className="mt-4 space-y-1.5 font-mono text-xs text-muted-foreground">
                      {p.details.map((detail) => (
                        <li key={detail} className="flex items-center gap-2">
                          <span aria-hidden="true" className="text-[var(--cm-accent)]">
                            -
                          </span>
                          <span>{detail}</span>
                        </li>
                      ))}
                    </ul>
                  </div>

                  <div className="flex flex-wrap gap-2 border-t border-border pt-4">
                    <Button
                      size="sm"
                      className="h-11 rounded-lg px-4 transition-transform duration-150 active:scale-[0.97] md:h-9 md:px-3.5"
                      render={<a href={p.primaryHref} />}
                    >
                      <Download className="size-3.5" strokeWidth={1.5} aria-hidden="true" />
                      <span>{p.primaryLabel}</span>
                    </Button>
                    <Button
                      variant="outline"
                      size="sm"
                      className="h-11 rounded-lg px-4 transition-transform duration-150 active:scale-[0.97] md:h-9 md:px-3.5"
                      render={<a href={p.secondaryHref} />}
                    >
                      <span>{p.secondaryLabel}</span>
                    </Button>
                  </div>
                </Card>
              </StaggerItem>
            )
          })}
        </StaggerGroup>

        <Reveal delay={0.08} className="mt-4">
          <Card className="flex flex-col items-start justify-between gap-4 border border-border bg-card px-6 py-4 shadow-none ring-0 sm:flex-row sm:items-center">
            <div className="flex items-center gap-3">
              <FileCheck2
                className="size-4 shrink-0 text-muted-foreground"
                strokeWidth={1.5}
                aria-hidden="true"
              />
              <div>
                <p className="text-sm font-medium text-foreground">
                  SHA-256 release verification
                </p>
                <p className="text-xs text-[var(--cm-secondary)]">
                  Every asset on GitHub Releases ships with checksums generated by the CI runner.
                </p>
              </div>
            </div>
            <Button
              variant="outline"
              size="sm"
              className="h-11 w-full shrink-0 rounded-lg px-4 font-mono text-xs active:scale-[0.97] sm:w-auto md:h-9 md:px-3.5"
              render={<a href={`${RELEASE_BASE}/SHA256SUMS.txt`} />}
            >
              SHA256SUMS.txt
            </Button>
          </Card>
        </Reveal>
      </section>

      <section
        id="cli"
        className="mx-auto max-w-[1200px] pt-16 pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6 md:pt-28"
      >
        <Reveal>
          <div className="grid grid-cols-1 items-end gap-4 md:grid-cols-[1.2fr_0.8fr]">
            <div>
              <p className="font-mono text-xs text-[var(--cm-accent)]">
                Automation &amp; config
              </p>
              <h2 className="mt-2 text-[28px] leading-[1.12] font-medium tracking-[-0.025em] text-foreground md:text-[36px]">
                Same file for menus and scripts
              </h2>
            </div>
            <p className="text-sm leading-relaxed text-[var(--cm-secondary)] md:justify-self-end md:max-w-sm">
              Launch without flags for the arrow-key menu or invoke deterministic CLI subcommands and JSON policy overrides.
            </p>
          </div>
        </Reveal>

        <Reveal delay={0.06} className="mt-8 grid grid-cols-1 gap-4 lg:grid-cols-2">
          <div className="min-w-0 overflow-hidden rounded-xl border border-[var(--cm-console-border)] bg-[var(--cm-console-bg)] text-[var(--cm-console-ink)]">
            <div className="flex items-center justify-between gap-2 border-b border-[var(--cm-console-border)] bg-[var(--cm-console-surface)] px-4 py-2.5">
              <span className="font-mono text-xs text-[var(--cm-console-muted)]">
                CLI subcommands
              </span>
              <CopyButton text={CLI_SNIPPET} label="Copy all CLI subcommands" />
            </div>
            <pre
              tabIndex={0}
              className="overflow-x-auto overscroll-x-contain p-4 font-mono text-xs leading-relaxed text-[var(--cm-console-ink)]"
            >
              <code>{CLI_SNIPPET}</code>
            </pre>
          </div>

          <div className="flex min-w-0 flex-col justify-between overflow-hidden rounded-xl border border-[var(--cm-console-border)] bg-[var(--cm-console-bg)] text-[var(--cm-console-ink)]">
            <div>
              <div className="flex items-center justify-between gap-2 border-b border-[var(--cm-console-border)] bg-[var(--cm-console-surface)] px-4 py-2.5">
                <span className="font-mono text-xs text-[var(--cm-console-muted)]">
                  config.json (default policy)
                </span>
                <CopyButton text={CONFIG_JSON} label="Copy default config.json" />
              </div>
              <pre
                tabIndex={0}
                className="overflow-x-auto overscroll-x-contain p-4 font-mono text-xs leading-relaxed text-[var(--cm-console-ink)]"
              >
                <code>{CONFIG_JSON}</code>
              </pre>
            </div>
            <div className="border-t border-[var(--cm-console-border)] px-4 py-2.5 font-mono text-xs text-[var(--cm-console-muted)]">
              %APPDATA%\ClaudeManager\config.json · ~/.config/ClaudeManager/config.json
            </div>
          </div>
        </Reveal>
      </section>
    </>
  )
}
