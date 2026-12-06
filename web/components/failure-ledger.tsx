"use client"

import { Check, X } from "lucide-react"
import { Card } from "@/components/ui/card"
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table"
import { Reveal } from "@/components/motion-primitives"
import { FAILURE_MODES } from "@/lib/data"

export function FailureLedgerSection() {
  return (
    <section
      id="compare"
      className="mx-auto max-w-[1200px] pt-16 pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6 md:pt-28"
    >
      <Reveal>
        <div className="grid grid-cols-1 items-end gap-4 md:grid-cols-[1.2fr_0.8fr]">
          <div>
            <p className="font-mono text-xs text-[var(--cm-accent)]">Common failure modes</p>
            <h2 className="mt-2 text-[28px] leading-[1.12] font-medium tracking-[-0.025em] text-foreground md:text-[36px]">
              Why ClaudeManager
            </h2>
          </div>
          <p className="text-sm leading-relaxed text-[var(--cm-secondary)] md:justify-self-end md:max-w-sm">
            Six concrete gaps between seeing a VPN icon connected and knowing Claude Desktop cannot leak traffic.
          </p>
        </div>
      </Reveal>

      <Reveal delay={0.06} className="mt-8">
        <Card className="gap-0 border border-border bg-card p-0 shadow-none ring-0">
          {/* Mobile stacked layout: full-width readability without 3-column table cramping */}
          <div className="divide-y divide-border md:hidden">
            {FAILURE_MODES.map((row) => (
              <div key={row.id} className="space-y-3 p-4">
                <div className="font-mono text-xs text-muted-foreground tabular-nums">
                  {row.id}
                </div>
                <div className="flex items-start gap-2.5 text-sm leading-snug text-[var(--cm-secondary)]">
                  <X
                    className="mt-0.5 size-4 shrink-0 text-[var(--cm-bad)]"
                    strokeWidth={1.5}
                    aria-hidden="true"
                  />
                  <span>{row.without}</span>
                </div>
                <div className="flex items-start gap-2.5 text-sm leading-snug font-medium text-foreground">
                  <Check
                    className="mt-0.5 size-4 shrink-0 text-[var(--cm-ok)]"
                    strokeWidth={1.75}
                    aria-hidden="true"
                  />
                  <span>{row.withGuard}</span>
                </div>
              </div>
            ))}
          </div>

          {/* Desktop/Tablet semantic comparison table */}
          <div className="hidden md:block">
            <Table>
              <TableHeader>
                <TableRow className="border-b border-border bg-muted/50 hover:bg-muted/50">
                  <TableHead className="h-11 w-14 pl-5 font-mono text-xs text-muted-foreground">
                    #
                  </TableHead>
                  <TableHead className="h-11 px-4 text-xs font-medium text-muted-foreground">
                    Without a guard
                  </TableHead>
                  <TableHead className="h-11 px-4 pr-5 text-xs font-medium text-foreground">
                    With ClaudeManager
                  </TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {FAILURE_MODES.map((row) => (
                  <TableRow key={row.id} className="border-border hover:bg-muted/35">
                    <TableCell className="py-4 pl-5 font-mono text-xs text-muted-foreground tabular-nums">
                      {row.id}
                    </TableCell>
                    <TableCell className="py-4 px-4 whitespace-normal">
                      <div className="flex items-start gap-2.5 text-sm leading-snug text-[var(--cm-secondary)]">
                        <X
                          className="mt-0.5 size-4 shrink-0 text-[var(--cm-bad)]"
                          strokeWidth={1.5}
                          aria-hidden="true"
                        />
                        <span>{row.without}</span>
                      </div>
                    </TableCell>
                    <TableCell className="py-4 px-4 pr-5 whitespace-normal">
                      <div className="flex items-start gap-2.5 text-sm leading-snug font-medium text-foreground">
                        <Check
                          className="mt-0.5 size-4 shrink-0 text-[var(--cm-ok)]"
                          strokeWidth={1.75}
                          aria-hidden="true"
                        />
                        <span>{row.withGuard}</span>
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        </Card>
      </Reveal>
    </section>
  )
}
