"use client"

import * as React from "react"
import {
  Activity,
  Eye,
  Globe,
  Lock,
  PowerOff,
  ShieldCheck,
} from "lucide-react"
import { motion } from "motion/react"
import { Card } from "@/components/ui/card"
import { Kbd } from "@/components/ui/kbd"
import {
  Reveal,
  StaggerGroup,
  StaggerItem,
  UNSLOP_EASE,
} from "@/components/motion-primitives"
import { EXIT_CODES } from "@/lib/data"

const GATE_STEPS = [
  {
    id: "adapter",
    label: "Tunnel or proxy",
    detail: "Checks active VPN adapters and system proxy state while ignoring WSL, Hyper-V, Docker, VMware, and idle macOS utun noise.",
  },
  {
    id: "geo",
    label: "ipcheck.ing Geo-IP",
    detail: "Resolves exit country via lite.ipcheck.ing/json first; queries Cloudflare Trace, ipwho.is, and api.country.is only when ipcheck.ing fails.",
  },
  {
    id: "ipv6",
    label: "IPv6 leak probe",
    detail: "Detects public IPv6 connectivity bypassing IPv4 tunnels or reporting a country that diverges from IPv4.",
  },
  {
    id: "policy",
    label: "Country rule",
    detail: "Evaluates your Blocklist or Allowlist policy before any packet is sent to claude.ai or api.anthropic.com.",
  },
] as const

const SECONDARY_CONTROLS = [
  {
    icon: Eye,
    num: "03",
    title: "IPv6 leak probe",
    description:
      "Catches public IPv6 traffic bypassing an IPv4-only VPN tunnel, including exits whose country differs from your IPv4 exit.",
    meta: "v4 clean · v6 mismatch blocked",
  },
  {
    icon: PowerOff,
    num: "04",
    title: "Job-aware Safe Close",
    description:
      "Inspects downloads-under-way, session logs, child VM/SSH PIDs, and live TCP + I/O counters before teardown, then confirms 0 processes left.",
    meta: "wait · force · post-verified",
  },
  {
    icon: Activity,
    num: "05",
    title: "Watch Guard",
    description:
      "Polls tunnel and Geo-IP health every 5s from the console or tray and terminates Claude plus background services if the VPN drops.",
    meta: "5s interval · 2-strike rule",
  },
]

export function CoreControlsSection() {
  const [activeGateStep, setActiveGateStep] = React.useState(0)

  return (
    <section
      id="controls"
      className="mx-auto max-w-[1200px] pt-16 pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6 md:pt-28"
    >
      <Reveal>
        <div className="grid grid-cols-1 items-end gap-4 md:grid-cols-[1.2fr_0.8fr]">
          <div>
            <p className="font-mono text-xs text-[var(--cm-accent)]">Core controls</p>
            <h2 className="mt-2 text-[28px] leading-[1.12] font-medium tracking-[-0.025em] text-foreground md:text-[36px]">
              Every exit verified, nothing assumed
            </h2>
          </div>
          <p className="text-sm leading-relaxed text-[var(--cm-secondary)] md:justify-self-end md:max-w-sm">
            Six coordinated checks bound by one invariant: if any network state or service is uncertain, fail closed.
          </p>
        </div>
      </Reveal>

      <div className="mt-8 space-y-4">
        {/* Asymmetric top row: 2/3 primary launch gate + 1/3 Geo-IP consensus */}
        <Reveal delay={0.04}>
          <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
            <Card className="flex flex-col justify-between gap-5 border border-border bg-card p-6 shadow-none ring-0 lg:col-span-2">
              <div className="flex items-start justify-between gap-4">
                <div className="flex items-center gap-2.5">
                  <ShieldCheck className="size-4 text-muted-foreground" strokeWidth={1.5} aria-hidden="true" />
                  <h3 className="text-base font-medium text-foreground">
                    Fail-closed launch gate
                  </h3>
                </div>
                <span className="font-mono text-xs text-muted-foreground tabular-nums">
                  01
                </span>
              </div>

              <div
                role="tablist"
                aria-label="Launch gate verification steps"
                className="grid grid-cols-2 gap-2 sm:grid-cols-4"
              >
                {GATE_STEPS.map((step, index) => {
                  const selected = activeGateStep === index
                  return (
                    <button
                      key={step.id}
                      type="button"
                      role="tab"
                      aria-selected={selected}
                      onClick={() => setActiveGateStep(index)}
                      className="relative flex min-h-11 flex-col items-start justify-center gap-1 rounded-lg border px-3 py-2.5 text-left transition-colors duration-150 active:scale-[0.98]"
                      style={{
                        borderColor: selected ? "var(--cm-accent)" : "var(--border)",
                        backgroundColor: selected ? "var(--secondary)" : "var(--background)",
                      }}
                    >
                      <span className="font-mono text-[11px] text-muted-foreground tabular-nums">
                        Step 0{index + 1}
                      </span>
                      <span className="text-xs font-medium text-foreground">
                        {step.label}
                      </span>
                    </button>
                  )
                })}
              </div>

              <motion.p
                key={activeGateStep}
                initial={{ opacity: 0, y: 3 }}
                animate={{ opacity: 1, y: 0 }}
                transition={{ duration: 0.18, ease: UNSLOP_EASE }}
                className="border-t border-border pt-4 text-sm leading-relaxed text-[var(--cm-secondary)]"
              >
                {GATE_STEPS[activeGateStep].detail}
              </motion.p>
            </Card>

            <Card className="flex flex-col justify-between gap-5 border border-border bg-card p-6 shadow-none ring-0">
              <div className="flex items-start justify-between gap-4">
                <div className="flex items-center gap-2.5">
                  <Globe className="size-4 text-muted-foreground" strokeWidth={1.5} aria-hidden="true" />
                  <h3 className="text-base font-medium text-foreground">
                    Geo-IP consensus
                  </h3>
                </div>
                <span className="font-mono text-xs text-muted-foreground tabular-nums">
                  02
                </span>
              </div>

              <div className="space-y-2 rounded-lg border border-border bg-background p-3 font-mono text-xs">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-foreground">lite.ipcheck.ing</span>
                  <span className="text-[var(--cm-accent)]">Primary</span>
                </div>
                <div className="border-t border-border pt-2 text-muted-foreground">
                  Fallback only if unreachable:
                </div>
                <div className="flex items-center justify-between gap-2 text-[var(--cm-secondary)]">
                  <span>Cloudflare · ipwho.is · country.is</span>
                  <span className="shrink-0 tabular-nums">≥ 2 agree</span>
                </div>
              </div>

              <p className="text-sm leading-relaxed text-[var(--cm-secondary)]">
                Queries ipcheck.ing once cleanly without hammering secondary providers into 429 rate limits.
              </p>
            </Card>
          </div>
        </Reveal>

        {/* Secondary mechanics row: 3 uniform cards */}
        <StaggerGroup className="grid grid-cols-1 gap-4 md:grid-cols-3">
          {SECONDARY_CONTROLS.map((ctrl) => {
            const Icon = ctrl.icon
            return (
              <StaggerItem key={ctrl.num}>
                <Card className="flex h-full flex-col justify-between gap-4 border border-border bg-card p-6 shadow-none ring-0">
                  <div>
                    <div className="flex items-start justify-between gap-3">
                      <div className="flex items-center gap-2.5">
                        <Icon
                          className="size-4 shrink-0 text-muted-foreground"
                          strokeWidth={1.5}
                          aria-hidden="true"
                        />
                        <h3 className="text-base font-medium text-foreground">
                          {ctrl.title}
                        </h3>
                      </div>
                      <span className="font-mono text-xs text-muted-foreground tabular-nums">
                        {ctrl.num}
                      </span>
                    </div>
                    <p className="mt-3 text-sm leading-relaxed text-[var(--cm-secondary)]">
                      {ctrl.description}
                    </p>
                  </div>
                  <p className="border-t border-border pt-3 font-mono text-xs text-muted-foreground">
                    {ctrl.meta}
                  </p>
                </Card>
              </StaggerItem>
            )
          })}
        </StaggerGroup>

        {/* Bottom split row: Boot Hardening + Script Exit Codes */}
        <Reveal delay={0.08}>
          <Card className="flex flex-col justify-between gap-6 border border-border bg-card p-6 shadow-none ring-0 lg:flex-row lg:items-center">
            <div className="max-w-lg space-y-1.5">
              <div className="flex items-center gap-2.5">
                <Lock className="size-4 text-muted-foreground" strokeWidth={1.5} aria-hidden="true" />
                <h3 className="text-base font-medium text-foreground">
                  Boot startup hardening
                </h3>
                <span className="font-mono text-xs text-muted-foreground tabular-nums">
                  06
                </span>
              </div>
              <p className="text-sm leading-relaxed text-[var(--cm-secondary)]">
                Elevates via UAC on Windows to set <code className="font-mono text-xs text-foreground">CoworkVMService</code> to Manual startup, or unloads macOS LaunchAgents and Linux <code className="font-mono text-xs text-foreground">systemd --user</code> units.
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-x-5 gap-y-2 border-t border-border pt-4 lg:border-t-0 lg:border-l lg:pt-0 lg:pl-6">
              {EXIT_CODES.map((ec) => (
                <div key={ec.code} className="flex items-center gap-2 text-xs">
                  <Kbd className="font-mono tabular-nums">exit {ec.code}</Kbd>
                  <span
                    style={{
                      color:
                        ec.tone === "ok"
                          ? "var(--cm-ok)"
                          : ec.tone === "bad"
                            ? "var(--cm-bad)"
                            : ec.tone === "warn"
                              ? "var(--cm-warn)"
                              : "var(--cm-secondary)",
                    }}
                  >
                    {ec.meaning}
                  </span>
                </div>
              ))}
            </div>
          </Card>
        </Reveal>
      </div>
    </section>
  )
}
