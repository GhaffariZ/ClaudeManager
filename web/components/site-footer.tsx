import Image from "next/image"
import { Code2, Download } from "lucide-react"
import { Button } from "@/components/ui/button"
import { Kbd } from "@/components/ui/kbd"
import { Separator } from "@/components/ui/separator"
import { RELEASE_BASE, RELEASE_PAGE, RELEASE_TAG, REPO_URL, assetUrl } from "@/lib/data"

export function SiteFooter() {
  return (
    <footer className="mt-24 border-t border-border bg-[var(--surface-deep)]">
      <div className="mx-auto max-w-[1200px] px-6 py-14 md:py-16">
        <div className="flex flex-col justify-between gap-6 border-b border-border pb-12 md:flex-row md:items-end">
          <div>
            <p className="font-mono text-xs text-[var(--cm-accent)]">
              Open source · MIT License
            </p>
            <h2 className="mt-2 text-2xl font-medium tracking-[-0.02em] text-foreground md:text-3xl">
              Verify before launch and before disconnect
            </h2>
          </div>
          <div className="flex flex-wrap items-center gap-3">
            <Button
              size="lg"
              className="h-10 rounded-lg px-4 text-sm transition-transform duration-150 active:scale-[0.98]"
              render={<a href={RELEASE_PAGE} target="_blank" rel="noreferrer" />}
            >
              <Download className="size-4" strokeWidth={1.5} aria-hidden="true" />
              <span>Download {RELEASE_TAG}</span>
            </Button>
            <Button
              variant="outline"
              size="lg"
              className="h-10 rounded-lg bg-card px-4 text-sm"
              render={<a href={REPO_URL} target="_blank" rel="noreferrer" />}
            >
              <Code2 className="size-4" strokeWidth={1.5} aria-hidden="true" />
              <span>Source code</span>
            </Button>
          </div>
        </div>

        <div className="grid grid-cols-1 gap-10 pt-12 sm:grid-cols-2 lg:grid-cols-[1.5fr_1fr_1fr_1fr]">
          <div className="space-y-3">
            <a href="#top" className="inline-flex items-center gap-2 text-foreground">
              <Image
                src={assetUrl("/assets/logo.svg")}
                alt=""
                width={24}
                height={24}
                className="size-6 rounded-[6px]"
              />
              <span className="text-[15px] font-medium">ClaudeManager</span>
            </a>
            <p className="max-w-xs text-sm leading-relaxed text-[var(--cm-secondary)]">
              Single-file VPN launch gate, IPv6 leak probe, job-aware Safe Close, and boot hardening for Claude Desktop.
            </p>
            <p className="text-xs text-muted-foreground">
              Unofficial community tool. Not affiliated with Anthropic.
            </p>
          </div>

          <div>
            <h3 className="text-sm font-medium text-foreground">Product</h3>
            <ul className="mt-3 space-y-2 text-sm text-[var(--cm-secondary)]">
              <li><a href="#quick-start" className="transition-colors duration-150 hover:text-foreground">Quick start</a></li>
              <li><a href="#screenshots" className="transition-colors duration-150 hover:text-foreground">Live interface</a></li>
              <li><a href="#controls" className="transition-colors duration-150 hover:text-foreground">Core controls</a></li>
              <li><a href="#compare" className="transition-colors duration-150 hover:text-foreground">Comparison</a></li>
            </ul>
          </div>

          <div>
            <h3 className="text-sm font-medium text-foreground">Downloads</h3>
            <ul className="mt-3 space-y-2 text-sm text-[var(--cm-secondary)]">
              <li><a href={`${RELEASE_BASE}/ClaudeManager-win-x64.exe`} className="transition-colors duration-150 hover:text-foreground">Windows x64 (.exe)</a></li>
              <li><a href={`${RELEASE_BASE}/ClaudeManager-macos-arm64.tar.gz`} className="transition-colors duration-150 hover:text-foreground">macOS Apple Silicon</a></li>
              <li><a href={`${RELEASE_BASE}/ClaudeManager-linux-x64.tar.gz`} className="transition-colors duration-150 hover:text-foreground">Linux x64 (.tar.gz)</a></li>
              <li><a href={`${RELEASE_BASE}/SHA256SUMS.txt`} className="transition-colors duration-150 hover:text-foreground">SHA256SUMS.txt</a></li>
            </ul>
          </div>

          <div>
            <h3 className="text-sm font-medium text-foreground">Project</h3>
            <ul className="mt-3 space-y-2 text-sm text-[var(--cm-secondary)]">
              <li><a href={REPO_URL} target="_blank" rel="noreferrer" className="transition-colors duration-150 hover:text-foreground">GitHub repository</a></li>
              <li><a href={`${REPO_URL}/releases`} target="_blank" rel="noreferrer" className="transition-colors duration-150 hover:text-foreground">Releases</a></li>
              <li><a href={`${REPO_URL}/issues`} target="_blank" rel="noreferrer" className="transition-colors duration-150 hover:text-foreground">Issues</a></li>
              <li><a href={`${REPO_URL}/blob/main/LICENSE`} target="_blank" rel="noreferrer" className="transition-colors duration-150 hover:text-foreground">MIT license</a></li>
            </ul>
          </div>
        </div>

        <Separator className="my-8" />

        <div className="flex flex-wrap items-center justify-between gap-4 text-xs text-muted-foreground">
          <span>2026 ClaudeManager · Built with .NET 10 and Spectre.Console</span>
          <span className="inline-flex items-center gap-1.5">
            <span>Press</span>
            <Kbd>D</Kbd>
            <span>to switch theme</span>
          </span>
        </div>
      </div>
    </footer>
  )
}
