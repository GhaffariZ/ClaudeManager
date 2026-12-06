import type { Metadata, Viewport } from "next"
import { Geist, Geist_Mono } from "next/font/google"
import { Providers } from "@/components/providers"
import { assetUrl } from "@/lib/data"
import { cn } from "@/lib/utils"
import "./globals.css"

const geistSans = Geist({
  subsets: ["latin"],
  variable: "--font-sans",
  weight: ["400", "500", "600"],
})

const geistMono = Geist_Mono({
  subsets: ["latin"],
  variable: "--font-mono",
  weight: ["400", "500"],
})

export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
  viewportFit: "cover",
  interactiveWidget: "resizes-content",
  themeColor: [
    { media: "(prefers-color-scheme: light)", color: "#f7f4ee" },
    { media: "(prefers-color-scheme: dark)", color: "#161513" },
  ],
}

export const metadata: Metadata = {
  title: "ClaudeManager — Safe to open, safe to disconnect",
  description:
    "Lightweight single-file VPN launch gate, IPv6 leak probe, job-aware Safe Close, Watch Guard, and boot hardening for Claude Desktop across Windows, macOS, and Linux.",
  other: {
    "text-scale": "scale",
  },
  openGraph: {
    title: "ClaudeManager — Safe to open, safe to disconnect",
    description:
      "Single-file .NET 10 VPN launch gate and safe-teardown manager for Claude Desktop.",
    type: "website",
    url: "https://ghaffariz.github.io/ClaudeManager/",
    images: ["https://ghaffariz.github.io/ClaudeManager/assets/screenshots/dashboard-menu.png"],
  },
  icons: {
    icon: [
      { url: assetUrl("/assets/logo.svg"), type: "image/svg+xml" },
      { url: assetUrl("/assets/icon.png"), type: "image/png" },
    ],
  },
}

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode
}>) {
  return (
    <html
      lang="en"
      suppressHydrationWarning
      className={cn("antialiased", geistSans.variable, geistMono.variable)}
    >
      <body>
        <a className="skip-link" href="#main-content">
          Skip to main content
        </a>
        <Providers>{children}</Providers>
      </body>
    </html>
  )
}
