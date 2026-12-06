"use client"

import * as React from "react"
import { ArrowRight, Download, ShieldAlert, ShieldCheck, Terminal } from "lucide-react"
import { AnimatePresence, motion } from "motion/react"
import { Button } from "@/components/ui/button"
import { Kbd } from "@/components/ui/kbd"
import { UNSLOP_EASE } from "@/components/motion-primitives"
import { TunnelRibbons } from "@/components/tunnel-ribbons"
import { useDetectedOs } from "@/lib/use-client-env"
import {
  HERO_SCENARIOS,
  QUICK_START,
  RELEASE_PAGE,
  RELEASE_TAG,
  type GateSimKey,
} from "@/lib/data"

export function HeroSection() {
  const os = useDetectedOs()
  const [scenario, setScenario] = React.useState<GateSimKey>("ready")

  const currentOs = QUICK_START[os]
  const currentGate = HERO_SCENARIOS[scenario]

  return (
    <section
      id="top"
      aria-labelledby="hero-title"
      className="relative isolate flex min-h-[calc(100svh-56px)] flex-col justify-between overflow-hidden border-b border-border bg-background pt-16 pb-12 md:pt-24 md:pb-16"
    >
      <TunnelRibbons />

      <div className="relative z-10 mx-auto w-full max-w-[1200px] px-6">
        <div className="mx-auto max-w-[40rem] text-center">
          <motion.div
            initial={{ opacity: 0, y: 6 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.36, ease: UNSLOP_EASE }}
            className="inline-flex flex-wrap items-center justify-center gap-2 font-mono text-xs text-muted-foreground"
          >
            <span
              aria-hidden="true"
              className="size-2 rounded-full bg-[var(--cm-ok)]"
            />
            <span>ClaudeManager {RELEASE_TAG}</span>
            <span aria-hidden="true">·</span>
            <span>Windows, macOS, Linux</span>
            <span aria-hidden="true">·</span>
            <a
              href={RELEASE_PAGE}
              target="_blank"
              rel="noreferrer"
              className="inline-flex items-center gap-1 text-foreground underline-offset-4 transition-colors duration-150 hover:text-[var(--cm-accent)] hover:underline"
            >
              <span>Release notes</span>
              <ArrowRight className="size-3" strokeWidth={1.5} aria-hidden="true" />
            </a>
          </motion.div>

          <motion.h1
            id="hero-title"
            initial={{ opacity: 0, y: 10 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.42, delay: 0.05, ease: UNSLOP_EASE }}
            className="mt-6 text-[38px] leading-[1.03] font-medium tracking-[-0.03em] text-foreground sm:text-[52px] md:text-[64px]"
          >
            Safe to open
            <br />
            <span className="text-[var(--cm-secondary)]">Safe to disconnect</span>
          </motion.h1>

          <motion.p
            initial={{ opacity: 0, y: 10 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.42, delay: 0.1, ease: UNSLOP_EASE }}
            className="mx-auto mt-5 max-w-[34rem] text-base leading-relaxed text-[var(--cm-secondary)] md:text-lg"
          >
            Verifies your VPN tunnel, Geo-IP, and IPv6 route before Claude Desktop launches, then confirms every process and background VM service stops before you switch the VPN off.
          </motion.p>

          <motion.div
            initial={{ opacity: 0, y: 8 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.4, delay: 0.15, ease: UNSLOP_EASE }}
            className="mt-8 flex flex-wrap items-center justify-center gap-3"
          >
            <Button
              size="lg"
              className="h-11 rounded-lg px-5 text-sm font-medium transition-transform duration-150 active:scale-[0.98]"
              render={<a href={currentOs.downloadHref} />}
            >
              <Download className="size-4" strokeWidth={1.5} aria-hidden="true" />
              <span>{currentOs.ctaLabel}</span>
            </Button>

            <Button
              variant="outline"
              size="lg"
              className="h-11 rounded-lg bg-card px-5 text-sm font-medium text-foreground transition-colors duration-150 hover:bg-muted active:scale-[0.98]"
              render={<a href="#quick-start" />}
            >
              <Terminal className="size-4 text-muted-foreground" strokeWidth={1.5} aria-hidden="true" />
              <span>Quick start</span>
            </Button>
          </motion.div>
        </div>

        {/* Interactive product preview rising cleanly inside hero viewport */}
        <motion.div
          initial={{ opacity: 0, y: 12 }}
          animate={{ opacity: 1, y: 0 }}
          transition={{ duration: 0.48, delay: 0.2, ease: UNSLOP_EASE }}
          className="mx-auto mt-12 max-w-[46rem]"
        >
          <div className="overflow-hidden rounded-xl border border-[var(--cm-console-border)] bg-[var(--cm-console-bg)] text-[var(--cm-console-ink)] shadow-lg dark:shadow-none">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[var(--cm-console-border)] bg-[var(--cm-console-surface)] px-4 py-2.5">
              <div className="flex items-center gap-2 font-mono text-xs text-[var(--cm-console-muted)]">
                <span
                  aria-hidden="true"
                  className="size-2 rounded-full"
                  style={{
                    backgroundColor:
                      currentGate.tone === "ok"
                        ? "var(--cm-ok)"
                        : currentGate.tone === "warn"
                          ? "var(--cm-warn)"
                          : "var(--cm-bad)",
                  }}
                />
                <span>{currentGate.command}</span>
              </div>

              <div
                role="tablist"
                aria-label="Inspect gate state"
                className="inline-flex items-center rounded-lg border border-[var(--cm-console-border)] bg-[var(--cm-console-bg)] p-0.5"
              >
                {(Object.keys(HERO_SCENARIOS) as GateSimKey[]).map((key) => {
                  const active = scenario === key
                  return (
                    <button
                      key={key}
                      type="button"
                      role="tab"
                      aria-selected={active}
                      onClick={() => setScenario(key)}
                      className="relative rounded-md px-2.5 py-1 font-mono text-xs font-medium transition-colors duration-150"
                      style={{
                        color: active ? "var(--cm-console-ink)" : "var(--cm-console-muted)",
                      }}
                    >
                      {active && (
                        <motion.span
                          layoutId="hero-gate-tab"
                          transition={{ duration: 0.2, ease: UNSLOP_EASE }}
                          className="absolute inset-0 rounded-md bg-white/10"
                        />
                      )}
                      <span className="relative z-10">{HERO_SCENARIOS[key].label}</span>
                    </button>
                  )
                })}
              </div>
            </div>

            <div className="p-4 sm:p-5">
              <AnimatePresence mode="wait">
                <motion.div
                  key={scenario}
                  initial={{ opacity: 0, y: 4 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={{ opacity: 0, y: -4 }}
                  transition={{ duration: 0.18, ease: UNSLOP_EASE }}
                  className="space-y-4"
                >
                  <div className="flex flex-wrap items-center justify-between gap-2 border-b border-[var(--cm-console-border)] pb-3">
                    <div className="flex items-center gap-2 font-mono text-xs">
                      {currentGate.tone === "bad" ? (
                        <ShieldAlert className="size-4 text-[var(--cm-bad)]" strokeWidth={1.5} aria-hidden="true" />
                      ) : (
                        <ShieldCheck
                          className="size-4"
                          style={{
                            color:
                              currentGate.tone === "ok" ? "var(--cm-ok)" : "var(--cm-warn)",
                          }}
                          strokeWidth={1.5}
                          aria-hidden="true"
                        />
                      )}
                      <span
                        className="shrink-0 whitespace-nowrap font-medium"
                        style={{
                          color:
                            currentGate.tone === "ok"
                              ? "var(--cm-ok)"
                              : currentGate.tone === "warn"
                                ? "var(--cm-warn)"
                                : "var(--cm-bad)",
                        }}
                      >
                        {currentGate.status}
                      </span>
                      <span className="text-[var(--cm-console-muted)]">·</span>
                      <span className="text-[var(--cm-console-muted)]">
                        {currentGate.summary}
                      </span>
                    </div>
                  </div>

                  <dl className="grid grid-cols-1 gap-x-8 gap-y-2 font-mono text-xs sm:grid-cols-2">
                    {currentGate.lines.map((row) => (
                      <div
                        key={row.key}
                        className="flex items-baseline justify-between gap-3 py-0.5"
                      >
                        <dt className="shrink-0 whitespace-nowrap text-[var(--cm-console-muted)]">
                          {row.key}
                        </dt>
                        <dd
                          className="text-right tabular-nums"
                          style={{
                            color:
                              row.tone === "ok"
                                ? "var(--cm-ok)"
                                : row.tone === "warn"
                                  ? "var(--cm-warn)"
                                  : row.tone === "bad"
                                    ? "var(--cm-bad)"
                                    : "var(--cm-console-ink)",
                          }}
                        >
                          {row.value}
                        </dd>
                      </div>
                    ))}
                  </dl>

                  <div className="flex flex-wrap items-center justify-between gap-2 border-t border-[var(--cm-console-border)] pt-3 font-mono text-xs text-[var(--cm-console-muted)]">
                    <span>{currentGate.outcome}</span>
                    <span className="hidden items-center gap-1.5 sm:inline-flex">
                      <span>Toggle theme with</span>
                      <Kbd className="border border-white/15 bg-white/10 text-[var(--cm-console-ink)]">
                        D
                      </Kbd>
                    </span>
                  </div>
                </motion.div>
              </AnimatePresence>
            </div>
          </div>
        </motion.div>
      </div>
    </section>
  )
}
