"use client"

import * as React from "react"
import { Check, Copy } from "lucide-react"
import { Button } from "@/components/ui/button"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"

interface CopyButtonProps {
  text: string
  label?: string
}

export function CopyButton({ text, label = "Copy command" }: CopyButtonProps) {
  const [status, setStatus] = React.useState<"idle" | "copied" | "failed">("idle")
  const timerRef = React.useRef<number | null>(null)

  React.useEffect(() => {
    return () => {
      if (timerRef.current) window.clearTimeout(timerRef.current)
    }
  }, [])

  const handleCopy = async () => {
    if (timerRef.current) window.clearTimeout(timerRef.current)
    let ok = false
    try {
      await navigator.clipboard.writeText(text)
      ok = true
    } catch {
      const area = document.createElement("textarea")
      area.value = text
      area.setAttribute("readonly", "")
      area.style.cssText = "position:fixed;top:0;opacity:0"
      document.body.append(area)
      area.select()
      try {
        ok = document.execCommand("copy")
      } finally {
        area.remove()
      }
    }

    setStatus(ok ? "copied" : "failed")
    timerRef.current = window.setTimeout(() => {
      setStatus("idle")
    }, 1800)
  }

  return (
    <div className="relative inline-flex items-center">
      <Tooltip>
        <TooltipTrigger
          render={
            <Button
              type="button"
              variant="ghost"
              size="xs"
              onClick={handleCopy}
              aria-label={label}
              className="h-10 min-w-[44px] gap-1.5 rounded-md border border-[var(--cm-console-border)] bg-transparent px-3 text-xs font-medium text-[var(--cm-console-muted)] transition-[background-color,color,transform] duration-150 active:scale-[0.97] md:h-7 md:min-w-0 md:px-2 [@media(hover:hover)_and_(pointer:fine)]:hover:bg-white/5 [@media(hover:hover)_and_(pointer:fine)]:hover:text-[var(--cm-console-ink)]"
            />
          }
        >
          {status === "copied" ? (
            <Check className="size-3.5 text-[var(--cm-ok)]" strokeWidth={1.75} />
          ) : (
            <Copy className="size-3.5" strokeWidth={1.5} />
          )}
          <span>{status === "copied" ? "Copied" : status === "failed" ? "Failed" : "Copy"}</span>
        </TooltipTrigger>
        <TooltipContent side="top">
          {status === "copied" ? "Copied to clipboard" : label}
        </TooltipContent>
      </Tooltip>
      <span role="status" className="sr-only">
        {status === "copied" ? "Copied" : status === "failed" ? "Copy failed" : ""}
      </span>
    </div>
  )
}
