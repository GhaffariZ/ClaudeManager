"use client"

import * as React from "react"
import { AnimatePresence, motion } from "motion/react"
import { Card } from "@/components/ui/card"
import { Kbd } from "@/components/ui/kbd"
import { CopyButton } from "@/components/copy-button"
import { Reveal, UNSLOP_EASE } from "@/components/motion-primitives"
import { QUICK_START, type OsKey } from "@/lib/data"
import { useDetectedOs } from "@/lib/use-client-env"

const METRICS = [
  { label: "Geo-IP sources", value: "4", note: "1 primary + 3 fallback" },
  { label: "Desktop platforms", value: "3", note: "Win · macOS · Linux" },
  { label: "CI test coverage", value: "48", note: "71 test cases" },
  { label: "Idle footprint", value: "14 MB", note: "Single .NET 10 binary" },
]

export function QuickStartSection() {
  const detectedOs = useDetectedOs()
  const [selectedOs, setSelectedOs] = React.useState<OsKey | null>(null)
  const os = selectedOs ?? detectedOs

  const activeData = QUICK_START[os]

  return (
    <section
      id="quick-start"
      className="mx-auto max-w-[1200px] pt-16 pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6 md:pt-28"
    >
      <Reveal>
        <div className="grid grid-cols-1 items-end gap-4 md:grid-cols-[1.2fr_0.8fr]">
          <div>
            <p className="font-mono text-xs text-[var(--cm-accent)]">Quick start</p>
            <h2 className="mt-2 text-[28px] leading-[1.12] font-medium tracking-[-0.025em] text-foreground md:text-[36px]">
              Download, run, guard
            </h2>
          </div>
          <p className="text-sm leading-relaxed text-[var(--cm-secondary)] md:justify-self-end md:max-w-sm">
            No installer, no background runtime prerequisite, and zero packets reach Anthropic before tunnel checks pass.
          </p>
        </div>
      </Reveal>

      <Reveal delay={0.05} className="mt-8">
        <Card className="gap-0 border border-border bg-card p-0 shadow-none ring-0">
          {/* Calm hairline metric row matching /unslop tabular style */}
          <dl className="grid grid-cols-2 gap-px border-b border-border bg-border lg:grid-cols-4">
            {METRICS.map((m) => (
              <div key={m.label} className="flex flex-col gap-1.5 bg-card p-4 sm:p-5">
                <dt className="text-xs text-muted-foreground">{m.label}</dt>
                <div className="flex flex-col gap-0.5 sm:flex-row sm:items-baseline sm:justify-between sm:gap-2">
                  <dd className="text-xl font-medium tracking-tight whitespace-nowrap text-foreground tabular-nums sm:text-2xl">
                    {m.value}
                  </dd>
                  <span className="font-mono text-[11px] text-muted-foreground sm:text-xs">
                    {m.note}
                  </span>
                </div>
              </div>
            ))}
          </dl>

          {/* OS Tab Toolbar */}
          <div className="flex flex-col items-stretch justify-between gap-2.5 border-b border-border px-4 py-3.5 sm:flex-row sm:items-center sm:px-5">
            <div
              role="tablist"
              aria-label="Select operating system"
              className="grid w-full grid-cols-3 rounded-lg border border-border bg-muted p-0.5 sm:inline-flex sm:w-auto"
            >
              {(Object.keys(QUICK_START) as OsKey[]).map((key) => {
                const active = os === key
                return (
                  <button
                    key={key}
                    type="button"
                    role="tab"
                    aria-selected={active}
                    onClick={() => setSelectedOs(key)}
                    className="relative flex min-h-11 items-center justify-center rounded-md px-3 py-1.5 text-sm font-medium transition-colors duration-150 active:scale-[0.98] sm:min-h-8"
                    style={{
                      color: active ? "var(--foreground)" : "var(--cm-secondary)",
                    }}
                  >
                    {active && (
                      <motion.span
                        layoutId="qs-os-tab"
                        transition={{ duration: 0.2, ease: UNSLOP_EASE }}
                        className="absolute inset-0 rounded-md border border-border bg-card shadow-xs dark:shadow-none"
                      />
                    )}
                    <span className="relative z-10">{QUICK_START[key].label}</span>
                  </button>
                )
              })}
            </div>

            <a
              href="#download"
              className="inline-flex min-h-10 items-center font-mono text-xs text-muted-foreground transition-colors duration-150 sm:min-h-0 [@media(hover:hover)_and_(pointer:fine)]:hover:text-foreground"
            >
              Jump to direct release binaries
            </a>
          </div>

          {/* 3-Step Cards */}
          <AnimatePresence mode="wait">
            <motion.div
              key={os}
              initial={{ opacity: 0, y: 6 }}
              animate={{ opacity: 1, y: 0 }}
              exit={{ opacity: 0, y: -4 }}
              transition={{ duration: 0.2, ease: UNSLOP_EASE }}
              className="grid grid-cols-1 gap-4 p-5 lg:grid-cols-3"
            >
              {activeData.steps.map((step) => (
                <div
                  key={step.id}
                  className="flex min-w-0 flex-col justify-between gap-4 rounded-lg border border-border bg-background p-4"
                >
                  <div className="space-y-1.5">
                    <div className="flex items-center gap-2.5">
                      <Kbd className="font-mono text-xs">{step.step}</Kbd>
                      <h3 className="text-sm font-medium text-foreground">
                        {step.title}
                      </h3>
                    </div>
                    <p className="text-sm leading-relaxed text-[var(--cm-secondary)]">
                      {step.description}
                    </p>
                  </div>

                  <div className="overflow-hidden rounded-lg border border-[var(--cm-console-border)] bg-[var(--cm-console-bg)] text-[var(--cm-console-ink)]">
                    <div className="flex items-center justify-between gap-2 border-b border-[var(--cm-console-border)] bg-[var(--cm-console-surface)] px-3 py-2">
                      <span className="font-mono text-xs text-[var(--cm-console-muted)]">
                        {step.shell}
                      </span>
                      <CopyButton
                        text={step.command}
                        label={`Copy ${step.title.toLowerCase()} command`}
                      />
                    </div>
                    <pre
                      tabIndex={0}
                      className="overflow-x-auto overscroll-x-contain p-3 font-mono text-xs leading-relaxed whitespace-pre text-[var(--cm-console-ink)]"
                    >
                      <code>{step.command}</code>
                    </pre>
                    <div className="border-t border-[var(--cm-console-border)] px-3 py-2 font-mono text-xs text-[var(--cm-console-muted)]">
                      {step.result}
                    </div>
                  </div>
                </div>
              ))}
            </motion.div>
          </AnimatePresence>
        </Card>
      </Reveal>
    </section>
  )
}
