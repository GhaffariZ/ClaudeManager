"use client"

import * as React from "react"
import Image from "next/image"
import { useTheme } from "next-themes"
import { Menu, Moon, Sun } from "lucide-react"
import { Button } from "@/components/ui/button"
import { Kbd } from "@/components/ui/kbd"
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet"
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from "@/components/ui/tooltip"
import { ScrollProgressBar } from "@/components/motion-primitives"
import { REPO_URL, assetUrl } from "@/lib/data"
import { useIsClient } from "@/lib/use-client-env"

const NAV_LINKS = [
  { href: "#quick-start", label: "Quick start" },
  { href: "#screenshots", label: "Interface" },
  { href: "#controls", label: "Controls" },
  { href: "#compare", label: "Comparison" },
  { href: "#download", label: "Downloads" },
  { href: "#cli", label: "CLI" },
]

export function SiteHeader() {
  const { resolvedTheme, setTheme } = useTheme()
  const mounted = useIsClient()
  const [mobileOpen, setMobileOpen] = React.useState(false)

  const toggleTheme = () => {
    setTheme(resolvedTheme === "light" ? "dark" : "light")
  }

  return (
    <header className="sticky top-0 z-40 border-b border-border bg-background pt-[env(safe-area-inset-top,0px)]">
      <div className="mx-auto flex h-14 max-w-[1200px] items-center justify-between gap-4 pl-[max(1rem,env(safe-area-inset-left,0px))] pr-[max(1rem,env(safe-area-inset-right,0px))] sm:px-6">
        <a
          href="#top"
          className="flex min-h-11 min-w-0 items-center gap-2.5 text-foreground transition-opacity duration-150 active:opacity-75 md:min-h-0 [@media(hover:hover)_and_(pointer:fine)]:hover:opacity-85"
        >
          <Image
            src={assetUrl("/assets/logo.svg")}
            alt=""
            width={24}
            height={24}
            className="size-6 shrink-0 rounded-[6px]"
          />
          <span className="truncate text-[15px] font-medium tracking-normal">
            ClaudeManager
          </span>
        </a>

        <nav
          aria-label="Primary"
          className="hidden items-center gap-1 md:flex"
        >
          {NAV_LINKS.map((item) => (
            <a
              key={item.href}
              href={item.href}
              className="rounded-md px-3 py-1.5 text-sm font-normal text-[var(--cm-secondary)] transition-colors duration-150 hover:text-foreground"
            >
              {item.label}
            </a>
          ))}
        </nav>

        <div className="flex shrink-0 items-center gap-2">
          <a
            href={REPO_URL}
            target="_blank"
            rel="noreferrer"
            className="hidden items-center gap-1.5 rounded-md px-2.5 py-1.5 text-sm text-[var(--cm-secondary)] transition-colors duration-150 hover:text-foreground sm:inline-flex"
          >
            <svg
              className="size-4"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth="1.5"
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
            >
              <path d="M15 22v-4a4.8 4.8 0 0 0-1-3.5c3 0 6-2 6-5.5.08-1.25-.27-2.48-1-3.5.28-1.15.28-2.35 0-3.5 0 0-1 0-3 1.5-2.64-.5-5.36-.5-8 0C6 2 5 2 5 2c-.3 1.15-.3 2.35 0 3.5A5.403 5.403 0 0 0 4 9c0 3.5 3 5.5 6 5.5-.39.49-.68 1.05-.85 1.65-.17.6-.22 1.23-.15 1.85v4" />
              <path d="M9 18c-4.51 2-5-2-7-2" />
            </svg>
            <span>GitHub</span>
          </a>

          <Tooltip>
            <TooltipTrigger
              render={
                <Button
                  type="button"
                  variant="ghost"
                  size="icon-sm"
                  onClick={toggleTheme}
                  aria-label="Toggle color theme"
                  className="size-11 rounded-md text-[var(--cm-secondary)] transition-[color,transform] duration-150 active:scale-[0.96] md:size-8 [@media(hover:hover)_and_(pointer:fine)]:hover:text-foreground"
                />
              }
            >
              {mounted && resolvedTheme === "light" ? (
                <Moon className="size-4" strokeWidth={1.5} aria-hidden="true" />
              ) : (
                <Sun className="size-4" strokeWidth={1.5} aria-hidden="true" />
              )}
            </TooltipTrigger>
            <TooltipContent>
              <span>Switch theme</span>
              <Kbd>D</Kbd>
            </TooltipContent>
          </Tooltip>

          <Button
            size="sm"
            className="hidden h-8 rounded-lg px-3.5 text-sm font-medium transition-transform duration-150 active:scale-[0.98] sm:inline-flex"
            render={<a href="#download" />}
          >
            Download
          </Button>

          <Sheet open={mobileOpen} onOpenChange={setMobileOpen}>
            <SheetTrigger
              render={
                <Button
                  type="button"
                  variant="outline"
                  size="icon-sm"
                  aria-label="Open navigation menu"
                  className="relative transition-transform duration-150 active:scale-[0.96] md:hidden after:absolute after:-inset-[9px] after:content-['']"
                />
              }
            >
              <Menu className="size-4" strokeWidth={1.5} aria-hidden="true" />
            </SheetTrigger>
            <SheetContent
              side="right"
              className="w-[min(85vw,20rem)] overflow-y-auto overscroll-y-contain border-l border-border bg-card pt-[max(1.5rem,env(safe-area-inset-top,0px))] pr-[max(1.5rem,env(safe-area-inset-right,0px))] pb-[max(1.5rem,env(safe-area-inset-bottom,0px))] pl-6"
            >
              <SheetHeader className="p-0 pb-4">
                <SheetTitle className="flex items-center gap-2 text-base font-medium">
                  <Image
                    src={assetUrl("/assets/logo.svg")}
                    alt=""
                    width={20}
                    height={20}
                    className="size-5 rounded-[5px]"
                  />
                  <span>ClaudeManager</span>
                </SheetTitle>
              </SheetHeader>
              <nav aria-label="Mobile navigation" className="flex flex-col gap-1">
                {NAV_LINKS.map((item) => (
                  <a
                    key={item.href}
                    href={item.href}
                    onClick={() => setMobileOpen(false)}
                    className="flex min-h-11 items-center rounded-lg px-3 text-sm font-medium text-[var(--cm-secondary)] transition-colors duration-150 active:bg-muted active:text-foreground [@media(hover:hover)_and_(pointer:fine)]:hover:bg-muted [@media(hover:hover)_and_(pointer:fine)]:hover:text-foreground"
                  >
                    {item.label}
                  </a>
                ))}
                <a
                  href={REPO_URL}
                  target="_blank"
                  rel="noreferrer"
                  onClick={() => setMobileOpen(false)}
                  className="flex min-h-11 items-center gap-2 rounded-lg px-3 text-sm font-medium text-[var(--cm-secondary)] transition-colors duration-150 active:bg-muted active:text-foreground [@media(hover:hover)_and_(pointer:fine)]:hover:bg-muted [@media(hover:hover)_and_(pointer:fine)]:hover:text-foreground"
                >
                  <svg
                    className="size-4"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="1.5"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    aria-hidden="true"
                  >
                    <path d="M15 22v-4a4.8 4.8 0 0 0-1-3.5c3 0 6-2 6-5.5.08-1.25-.27-2.48-1-3.5.28-1.15.28-2.35 0-3.5 0 0-1 0-3 1.5-2.64-.5-5.36-.5-8 0C6 2 5 2 5 2c-.3 1.15-.3 2.35 0 3.5A5.403 5.403 0 0 0 4 9c0 3.5 3 5.5 6 5.5-.39.49-.68 1.05-.85 1.65-.17.6-.22 1.23-.15 1.85v4" />
                    <path d="M9 18c-4.51 2-5-2-7-2" />
                  </svg>
                  <span>GitHub repository</span>
                </a>
                <Button
                  className="mt-4 h-11 w-full rounded-lg active:scale-[0.98]"
                  render={
                    <a
                      href="#download"
                      onClick={() => setMobileOpen(false)}
                    />
                  }
                >
                  Download v1.3.1
                </Button>
              </nav>
            </SheetContent>
          </Sheet>
        </div>
      </div>
      <ScrollProgressBar />
    </header>
  )
}
