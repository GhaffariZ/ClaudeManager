"use client"

import * as React from "react"
import Image from "next/image"
import { AnimatePresence, motion } from "motion/react"
import { Card } from "@/components/ui/card"
import { Reveal, UNSLOP_EASE } from "@/components/motion-primitives"
import { SCREENS, assetUrl, type ScreenKey } from "@/lib/data"

export function InterfaceShowcaseSection() {
  const [screen, setScreen] = React.useState<ScreenKey>("dashboard")
  const active = SCREENS[screen]

  return (
    <section
      id="screenshots"
      className="mx-auto max-w-[1200px] pt-16 pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6 md:pt-28"
    >
      <Reveal>
        <div className="grid grid-cols-1 items-end gap-4 md:grid-cols-[1.2fr_0.8fr]">
          <div>
            <p className="font-mono text-xs text-[var(--cm-accent)]">Live interface</p>
            <h2 className="mt-2 text-[28px] leading-[1.12] font-medium tracking-[-0.025em] text-foreground md:text-[36px]">
              Clarity inside the terminal
            </h2>
          </div>
          <p className="text-sm leading-relaxed text-[var(--cm-secondary)] md:justify-self-end md:max-w-sm">
            Real captures from ClaudeManager showing the arrow-key menu, safe launch confirmation, verified teardown, and fail-closed block.
          </p>
        </div>
      </Reveal>

      <Reveal delay={0.05} className="mt-8">
        <Card className="gap-0 border border-border bg-card p-0 shadow-none ring-0">
          <div
            role="tablist"
            aria-label="Application screen views"
            className="grid grid-cols-2 gap-px border-b border-border bg-border md:grid-cols-4"
          >
            {(Object.keys(SCREENS) as ScreenKey[]).map((key) => {
              const item = SCREENS[key]
              const isActive = screen === key
              return (
                <button
                  key={key}
                  type="button"
                  role="tab"
                  aria-selected={isActive}
                  onClick={() => setScreen(key)}
                  className="relative flex min-h-12 items-center gap-2 px-3.5 py-2.5 text-left text-xs transition-colors duration-150 active:opacity-80 sm:px-4 sm:text-sm"
                  style={{
                    color: isActive ? "var(--foreground)" : "var(--cm-secondary)",
                    backgroundColor: isActive ? "var(--secondary)" : "var(--card)",
                  }}
                >
                  <span className="font-mono text-xs text-muted-foreground tabular-nums">
                    {item.num}
                  </span>
                  <span className="truncate font-medium">{item.label}</span>
                  {isActive && (
                    <motion.span
                      layoutId="screen-active-bar"
                      transition={{ duration: 0.22, ease: UNSLOP_EASE }}
                      className="absolute inset-x-0 bottom-0 h-[2px] bg-[var(--cm-accent)]"
                    />
                  )}
                </button>
              )
            })}
          </div>

          <figure className="p-4 sm:p-5">
            <div className="relative aspect-[16/9.4] overflow-hidden rounded-lg border border-[var(--cm-console-border)] bg-[var(--cm-console-bg)]">
              <AnimatePresence mode="wait">
                <motion.div
                  key={screen}
                  initial={{ opacity: 0, y: 4 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={{ opacity: 0, y: -4 }}
                  transition={{ duration: 0.2, ease: UNSLOP_EASE }}
                  className="size-full"
                >
                  <Image
                    src={assetUrl(active.src)}
                    alt={active.alt}
                    width={active.width}
                    height={active.height}
                    className="size-full object-contain"
                  />
                </motion.div>
              </AnimatePresence>
            </div>

            <figcaption className="mt-4 flex flex-wrap items-center gap-3 text-sm text-[var(--cm-secondary)]">
              <span className="inline-flex items-center gap-2 font-mono text-xs font-medium text-foreground">
                <span
                  aria-hidden="true"
                  className="size-2 rounded-full"
                  style={{
                    backgroundColor:
                      active.tone === "ok" ? "var(--cm-ok)" : "var(--cm-bad)",
                  }}
                />
                {active.status}
              </span>
              <span aria-hidden="true" className="text-muted-foreground">
                ·
              </span>
              <span>{active.caption}</span>
            </figcaption>
          </figure>
        </Card>
      </Reveal>
    </section>
  )
}
