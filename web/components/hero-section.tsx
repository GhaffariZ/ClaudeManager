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
      className="relative isolate flex min-h-[calc(100svh-56px)] flex-col justify-between overflow-hidden border-b border-border bg-background pt-12 pb-10 sm:pt-20 sm:pb-14 md:pt-24 md:pb-16"
    >
      <TunnelRibbons />

      <div className="relative z-10 mx-auto w-full max-w-[1200px] pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6">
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
            <span className="hidden sm:inline" aria-hidden="true">
              ·
            </span>
            <a
              href={RELEASE_PAGE}
              target="_blank"
              rel="noreferrer"
              className="inline-flex min-h-10 items-center gap-1 px-1.5 text-foreground underline-offset-4 transition-colors duration-150 sm:min-h-0 sm:px-0 [@media(hover:hover)_and_(pointer:fine)]:hover:text-[var(--cm-accent)] [@media(hover:hover)_and_(pointer:fine)]:hover:underline"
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
              className="h-11 w-full rounded-lg px-5 text-sm font-medium transition-transform duration-150 active:scale-[0.97] sm:w-auto"
              render={<a href={currentOs.downloadHref} />}
            >
              <Download className="size-4" strokeWidth={1.5} aria-hidden="true" />
              <span>{currentOs.ctaLabel}</span>
            </Button>

            <Button
              variant="outline"
              size="lg"
              className="h-11 w-full rounded-lg bg-card px-5 text-sm font-medium text-foreground transition-[background-color,transform] duration-150 active:scale-[0.97] sm:w-auto [@media(hover:hover)_and_(pointer:fine)]:hover:bg-muted"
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
            <div className="flex flex-col items-stretch justify-between gap-2.5 border-b border-[var(--cm-console-border)] bg-[var(--cm-console-surface)] px-3.5 py-2.5 sm:flex-row sm:items-center sm:px-4">
              <div className="flex items-center gap-2 font-mono text-xs text-[var(--cm-console-muted)]">
                <span
                  aria-hidden="true"
                  className="size-2 shrink-0 rounded-full"
                  style={{
                    backgroundColor:
                      currentGate.tone === "ok"
                        ? "var(--cm-ok)"
                        : currentGate.tone === "warn"
                          ? "var(--cm-warn)"
                          : "var(--cm-bad)",
                  }}
                />
                <span className="truncate">{currentGate.command}</span>
              </div>

              <div
                role="tablist"
                aria-label="Inspect gate state"
                className="grid grid-cols-3 rounded-lg border border-[var(--cm-console-border)] bg-[var(--cm-console-bg)] p-0.5 sm:inline-flex"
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
                      className="relative flex min-h-10 items-center justify-center rounded-md px-2 py-1 font-mono text-[11px] font-medium whitespace-nowrap transition-colors duration-150 active:scale-[0.98] sm:min-h-7 sm:px-2.5 sm:text-xs"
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
                  <div className="flex flex-col items-start gap-1.5 border-b border-[var(--cm-console-border)] pb-3 sm:flex-row sm:items-center sm:justify-between">
                    <div className="flex flex-col items-start gap-1 font-mono text-xs sm:flex-row sm:items-center sm:gap-2">
                      <span className="inline-flex items-center gap-1.5">
                        {currentGate.tone === "bad" ? (
                          <ShieldAlert className="size-4 shrink-0 text-[var(--cm-bad)]" strokeWidth={1.5} aria-hidden="true" />
                        ) : (
                          <ShieldCheck
                            className="size-4 shrink-0"
                            style={{
                              color:
                                currentGate.tone === "ok" ? "var(--cm-ok)" : "var(--cm-warn)",
                            }}
                            strokeWidth={1.5}
                            aria-hidden="true"
                          />
                        )}
                        <span
                          className="shrink-0 font-medium whitespace-nowrap"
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
                      </span>
                      <span className="hidden text-[var(--cm-console-muted)] sm:inline" aria-hidden="true">
                        ·
                      </span>
                      <span className="text-[var(--cm-console-muted)]">
                        {currentGate.summary}
                      </span>
                    </div>
                  </div>

                  <dl className="grid grid-cols-1 gap-x-8 gap-y-2.5 font-mono text-xs sm:grid-cols-2">
                    {currentGate.lines.map((row) => (
                      <div
                        key={row.key}
                        className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-0.5 py-0.5"
                      >
                        <dt className="shrink-0 whitespace-nowrap text-[var(--cm-console-muted)]">
                          {row.key}
                        </dt>
                        <dd
                          className="text-left tabular-nums sm:text-right"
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
