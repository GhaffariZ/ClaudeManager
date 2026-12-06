"use client"

import * as React from "react"
import { MotionConfig } from "motion/react"
import { useTheme } from "next-themes"
import { ThemeProvider } from "@/components/theme-provider"
import { TooltipProvider } from "@/components/ui/tooltip"

function ThemeChromeSync() {
  const { resolvedTheme } = useTheme()

  React.useEffect(() => {
    const color = resolvedTheme === "light" ? "#f7f4ee" : "#161513"
    const metas = document.querySelectorAll('meta[name="theme-color"]')
    metas.forEach((meta) => {
      meta.setAttribute("content", color)
    })
  }, [resolvedTheme])

  return null
}

export function Providers({ children }: { children: React.ReactNode }) {
  return (
    <ThemeProvider defaultTheme="dark">
      <ThemeChromeSync />
      <MotionConfig reducedMotion="user">
        <TooltipProvider delay={200}>{children}</TooltipProvider>
      </MotionConfig>
    </ThemeProvider>
  )
}
