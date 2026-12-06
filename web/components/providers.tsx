"use client"

import * as React from "react"
import { MotionConfig } from "motion/react"
import { ThemeProvider } from "@/components/theme-provider"
import { TooltipProvider } from "@/components/ui/tooltip"

export function Providers({ children }: { children: React.ReactNode }) {
  return (
    <ThemeProvider defaultTheme="dark">
      <MotionConfig reducedMotion="user">
        <TooltipProvider delay={200}>{children}</TooltipProvider>
      </MotionConfig>
    </ThemeProvider>
  )
}
