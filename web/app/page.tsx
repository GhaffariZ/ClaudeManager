import { SiteHeader } from "@/components/site-header"
import { HeroSection } from "@/components/hero-section"
import { QuickStartSection } from "@/components/quick-start"
import { InterfaceShowcaseSection } from "@/components/interface-showcase"
import { CoreControlsSection } from "@/components/core-controls"
import { FailureLedgerSection } from "@/components/failure-ledger"
import { DownloadsAndCliSection } from "@/components/downloads-cli"
import { SiteFooter } from "@/components/site-footer"

export default function Page() {
  return (
    <div className="min-h-dvh bg-background text-foreground">
      <SiteHeader />
      <main id="main-content" tabIndex={-1}>
        <HeroSection />
        <QuickStartSection />
        <InterfaceShowcaseSection />
        <CoreControlsSection />
        <FailureLedgerSection />
        <DownloadsAndCliSection />
      </main>
      <SiteFooter />
    </div>
  )
}
