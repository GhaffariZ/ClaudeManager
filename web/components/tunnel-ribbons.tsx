"use client"

import * as React from "react"
import { useTheme } from "next-themes"
import { useReducedMotion } from "motion/react"
import { useIsClient } from "@/lib/use-client-env"

interface CubicSpec {
  p0: [number, number]
  p1: [number, number]
  p2: [number, number]
  p3: [number, number]
}

function evalCubic(c: CubicSpec, t: number): [number, number] {
  const u = 1 - t
  const tt = t * t
  const uu = u * u
  const uuu = uu * u
  const ttt = tt * t
  const x =
    uuu * c.p0[0] + 3 * uu * t * c.p1[0] + 3 * u * tt * c.p2[0] + ttt * c.p3[0]
  const y =
    uuu * c.p0[1] + 3 * uu * t * c.p1[1] + 3 * u * tt * c.p2[1] + ttt * c.p3[1]
  return [x, y]
}

function evalTangent(c: CubicSpec, t: number): [number, number] {
  const u = 1 - t
  const dx =
    3 * u * u * (c.p1[0] - c.p0[0]) +
    6 * u * t * (c.p2[0] - c.p1[0]) +
    3 * t * t * (c.p3[0] - c.p2[0])
  const dy =
    3 * u * u * (c.p1[1] - c.p0[1]) +
    6 * u * t * (c.p2[1] - c.p1[1]) +
    3 * t * t * (c.p3[1] - c.p2[1])
  const len = Math.hypot(dx, dy) || 1
  return [dx / len, dy / len]
}

interface GateCheckpoint {
  t: number
  label: string
  align: "left" | "right"
}

const LEFT_GATES: GateCheckpoint[] = [
  { t: 0.24, label: "tunnel", align: "right" },
  { t: 0.51, label: "ipcheck.ing", align: "right" },
  { t: 0.78, label: "ipv6 clean", align: "right" },
]

const RIGHT_GATES: GateCheckpoint[] = [
  { t: 0.24, label: "watch 5s", align: "left" },
  { t: 0.52, label: "vm stopped", align: "left" },
  { t: 0.79, label: "0 procs", align: "left" },
]

export function TunnelRibbons() {
  const canvasRef = React.useRef<HTMLCanvasElement | null>(null)
  const { resolvedTheme } = useTheme()
  const prefersReduced = useReducedMotion()
  const mounted = useIsClient()

  React.useEffect(() => {
    if (!mounted) return
    const canvas = canvasRef.current
    if (!canvas) return
    const ctx = canvas.getContext("2d")
    if (!ctx) return

    const isDark = resolvedTheme !== "light"
    const pointer = { x: -9999, y: -9999, active: false, smoothX: 0, smoothY: 0 }
    let width = 0
    let height = 0
    let dpr = 1
    let rafId = 0
    let visible = true
    const startTime = performance.now()

    const resize = () => {
      const parent = canvas.parentElement
      if (!parent) return
      const rect = parent.getBoundingClientRect()
      dpr = Math.min(window.devicePixelRatio || 1, 2)
      width = rect.width
      height = rect.height
      canvas.width = Math.max(1, Math.floor(width * dpr))
      canvas.height = Math.max(1, Math.floor(height * dpr))
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
    }

    const onPointerMove = (event: PointerEvent) => {
      const rect = canvas.getBoundingClientRect()
      pointer.x = event.clientX - rect.left
      pointer.y = event.clientY - rect.top
      pointer.active =
        pointer.x >= 0 &&
        pointer.x <= rect.width &&
        pointer.y >= 0 &&
        pointer.y <= rect.height
    }

    const onPointerLeave = () => {
      pointer.active = false
    }

    const buildConduits = (timeSec: number): { left: CubicSpec; right: CubicSpec } => {
      const gutterSpan = width < 1024 ? 0.085 : 0.14
      const swayA = prefersReduced ? 0 : Math.sin(timeSec * 0.65) * 14
      const swayB = prefersReduced ? 0 : Math.cos(timeSec * 0.52) * 12

      // Smooth pointer tug localized to left or right gutter
      let pullL = 0
      let pullR = 0
      if (pointer.active && !prefersReduced) {
        if (pointer.smoothX < width * 0.35) {
          pullL = ((pointer.smoothX - width * 0.1) / (width * 0.25)) * 18
        } else if (pointer.smoothX > width * 0.65) {
          pullR = ((pointer.smoothX - width * 0.9) / (width * 0.25)) * 18
        }
      }

      const left: CubicSpec = {
        p0: [width * 0.06, height * 0.96],
        p1: [width * (gutterSpan + 0.03) + swayA + pullL, height * 0.68],
        p2: [width * 0.03 - swayB + pullL * 0.7, height * 0.34],
        p3: [width * (gutterSpan + 0.015), height * 0.05],
      }

      const right: CubicSpec = {
        p0: [width * (1 - gutterSpan - 0.015), height * 0.05],
        p1: [width * 0.97 + swayB + pullR * 0.7, height * 0.35],
        p2: [width * (1 - gutterSpan - 0.03) - swayA + pullR, height * 0.69],
        p3: [width * 0.94, height * 0.96],
      }

      return { left, right }
    }

    const drawRibbonSide = (
      baseCurve: CubicSpec,
      gates: GateCheckpoint[],
      timeSec: number,
      accentHex: string,
      packetSpeed: number,
      isLeft: boolean
    ) => {
      const steps = 64
      const strandOffsets = [-18, -9, 0, 9, 18]
      const neutralRgb = isDark ? "239, 233, 222" : "31, 27, 22"
      const accentRgb = isDark ? "217, 119, 87" : "182, 75, 43"
      const semanticRgb = isLeft
        ? accentRgb
        : isDark
          ? "76, 195, 138"
          : "22, 163, 74"

      // Vertical mask fade gradient so ribbon filaments emerge gently
      const grad = ctx.createLinearGradient(0, 0, 0, height)
      grad.addColorStop(0, `rgba(${neutralRgb}, 0)`)
      grad.addColorStop(0.16, `rgba(${neutralRgb}, ${isDark ? 0.14 : 0.12})`)
      grad.addColorStop(0.5, `rgba(${neutralRgb}, ${isDark ? 0.2 : 0.16})`)
      grad.addColorStop(0.84, `rgba(${neutralRgb}, ${isDark ? 0.14 : 0.12})`)
      grad.addColorStop(1, `rgba(${neutralRgb}, 0)`)

      // Delicate translucent silk fill bounded by outer strands
      const outerA: [number, number][] = []
      const outerB: [number, number][] = []
      for (let i = 0; i <= steps; i++) {
        const t = i / steps
        const [bx, by] = evalCubic(baseCurve, t)
        const [tx, ty] = evalTangent(baseCurve, t)
        const nx = -ty
        const ny = tx
        const taper = Math.sin(t * Math.PI)
        const wave = prefersReduced ? 0 : Math.sin(t * 7.5 - timeSec * 1.4) * 3.5 * taper
        const span = 18 * (0.45 + 0.55 * taper)
        outerA.push([bx + nx * (span + wave), by + ny * (span + wave)])
        outerB.push([bx - nx * (span - wave), by - ny * (span - wave)])
      }

      ctx.beginPath()
      outerA.forEach(([x, y], idx) => (idx === 0 ? ctx.moveTo(x, y) : ctx.lineTo(x, y)))
      for (let i = outerB.length - 1; i >= 0; i--) {
        ctx.lineTo(outerB[i][0], outerB[i][1])
      }
      ctx.closePath()
      const silkGrad = ctx.createLinearGradient(0, 0, 0, height)
      silkGrad.addColorStop(0, `rgba(${semanticRgb}, 0)`)
      silkGrad.addColorStop(0.25, `rgba(${semanticRgb}, ${isDark ? 0.035 : 0.04})`)
      silkGrad.addColorStop(0.75, `rgba(${semanticRgb}, ${isDark ? 0.035 : 0.04})`)
      silkGrad.addColorStop(1, `rgba(${semanticRgb}, 0)`)
      ctx.fillStyle = silkGrad
      ctx.fill()

      // Individual crisp filaments
      strandOffsets.forEach((offset, sIdx) => {
        const isCenter = offset === 0
        ctx.beginPath()
        for (let i = 0; i <= steps; i++) {
          const t = i / steps
          const [bx, by] = evalCubic(baseCurve, t)
          const [tx, ty] = evalTangent(baseCurve, t)
          const nx = -ty
          const ny = tx
          const taper = 0.45 + 0.55 * Math.sin(t * Math.PI)
          const harmonic = prefersReduced
            ? 0
            : Math.sin(t * 8.2 - timeSec * 1.55 + sIdx * 0.55) * 2.8 * taper
          const px = bx + nx * (offset * taper + harmonic)
          const py = by + ny * (offset * taper + harmonic)
          if (i === 0) ctx.moveTo(px, py)
          else ctx.lineTo(px, py)
        }
        if (isCenter) {
          const spineGrad = ctx.createLinearGradient(0, 0, 0, height)
          spineGrad.addColorStop(0, `rgba(${semanticRgb}, 0)`)
          spineGrad.addColorStop(0.18, `rgba(${semanticRgb}, ${isDark ? 0.46 : 0.4})`)
          spineGrad.addColorStop(0.82, `rgba(${semanticRgb}, ${isDark ? 0.46 : 0.4})`)
          spineGrad.addColorStop(1, `rgba(${semanticRgb}, 0)`)
          ctx.strokeStyle = spineGrad
          ctx.lineWidth = 1.35
        } else {
          ctx.strokeStyle = grad
          ctx.lineWidth = 0.75
        }
        ctx.stroke()
      })

      // Traveling verification packet pulses on center & adjacent filaments
      const packetOffsets = [
        { phase: 0.08, lane: 0, len: 0.065, alpha: 0.92, color: semanticRgb },
        { phase: 0.42, lane: -9, len: 0.045, alpha: 0.52, color: neutralRgb },
        { phase: 0.72, lane: 0, len: 0.065, alpha: 0.92, color: semanticRgb },
        { phase: 0.88, lane: 9, len: 0.04, alpha: 0.45, color: neutralRgb },
      ]

      const activeTs: number[] = []

      packetOffsets.forEach((p, idx) => {
        const baseT = prefersReduced
          ? p.phase
          : (p.phase + timeSec * packetSpeed) % 1
        activeTs.push(baseT)
        const segSteps = 14
        const tStart = Math.max(0.02, baseT - p.len)
        const tEnd = Math.min(0.98, baseT)
        if (tEnd <= tStart) return

        ctx.beginPath()
        let headX = 0
        let headY = 0
        for (let j = 0; j <= segSteps; j++) {
          const t = tStart + ((tEnd - tStart) * j) / segSteps
          const [bx, by] = evalCubic(baseCurve, t)
          const [tx, ty] = evalTangent(baseCurve, t)
          const nx = -ty
          const ny = tx
          const taper = 0.45 + 0.55 * Math.sin(t * Math.PI)
          const sIdx = p.lane === -9 ? 1 : p.lane === 9 ? 3 : 2
          const harmonic = prefersReduced
            ? 0
            : Math.sin(t * 8.2 - timeSec * 1.55 + sIdx * 0.55) * 2.8 * taper
          const px = bx + nx * (p.lane * taper + harmonic)
          const py = by + ny * (p.lane * taper + harmonic)
          if (j === 0) ctx.moveTo(px, py)
          else ctx.lineTo(px, py)
          if (j === segSteps) {
            headX = px
            headY = py
          }
        }
        const edgeFade = Math.sin(baseT * Math.PI)
        ctx.strokeStyle = `rgba(${p.color}, ${(p.alpha * edgeFade).toFixed(3)})`
        ctx.lineWidth = idx % 2 === 0 ? 2 : 1.15
        ctx.lineCap = "round"
        ctx.stroke()

        if (p.lane === 0 && edgeFade > 0.15) {
          ctx.beginPath()
          ctx.arc(headX, headY, 2.3, 0, Math.PI * 2)
          ctx.fillStyle = accentHex
          ctx.globalAlpha = Math.min(1, edgeFade * 0.95)
          ctx.fill()
          ctx.globalAlpha = 1
        }
      })

      // Draw checkpoint gate ticks + label readouts on desktop viewports
      if (width >= 960) {
        ctx.font = '400 11px var(--font-mono), ui-monospace, Menlo, monospace'
        ctx.textBaseline = "middle"

        gates.forEach((gate) => {
          const [bx, by] = evalCubic(baseCurve, gate.t)
          const [tx, ty] = evalTangent(baseCurve, gate.t)
          const nx = -ty
          const ny = tx
          const taper = 0.45 + 0.55 * Math.sin(gate.t * Math.PI)
          const harmonic = prefersReduced
            ? 0
            : Math.sin(gate.t * 8.2 - timeSec * 1.55 + 1.1) * 2.8 * taper
          const gx = bx + nx * harmonic
          const gy = by + ny * harmonic

          // Measure proximity to nearest passing primary packet for transient ping
          const minDist = activeTs.reduce((best, tVal, i) => {
            if (i % 2 !== 0) return best
            return Math.min(best, Math.abs(tVal - gate.t))
          }, 1)
          const pulse = Math.max(0, 1 - minDist / 0.055)

          if (pulse > 0.05 && !prefersReduced) {
            ctx.beginPath()
            ctx.arc(gx, gy, 3.5 + (1 - pulse) * 9, 0, Math.PI * 2)
            ctx.strokeStyle = `rgba(${semanticRgb}, ${(pulse * 0.42).toFixed(3)})`
            ctx.lineWidth = 1
            ctx.stroke()
          }

          ctx.beginPath()
          ctx.arc(gx, gy, 3, 0, Math.PI * 2)
          ctx.fillStyle = isDark ? "#1c1a18" : "#fdfbf7"
          ctx.fill()
          ctx.lineWidth = 1.35
          ctx.strokeStyle =
            pulse > 0.2
              ? accentHex
              : `rgba(${semanticRgb}, ${isDark ? 0.55 : 0.45})`
          ctx.stroke()

          // Tick & mono label pointing gently inward
          const dir = gate.align === "right" ? 1 : -1
          const tickEndX = gx + dir * 14
          ctx.beginPath()
          ctx.moveTo(gx + dir * 5, gy)
          ctx.lineTo(tickEndX, gy)
          ctx.strokeStyle = `rgba(${neutralRgb}, ${isDark ? 0.16 : 0.18})`
          ctx.lineWidth = 1
          ctx.stroke()

          ctx.textAlign = gate.align === "right" ? "left" : "right"
          const labelAlpha = isDark
            ? 0.58 + pulse * 0.36
            : 0.64 + pulse * 0.30
          ctx.fillStyle = `rgba(${neutralRgb}, ${labelAlpha.toFixed(2)})`
          ctx.fillText(gate.label, tickEndX + dir * 6, gy)
        })
      }
    }

    const renderFrame = (now: number) => {
      if (width === 0 || height === 0) return
      const timeSec = (now - startTime) * 0.001

      // Smooth pointer coordinates
      if (pointer.active) {
        pointer.smoothX += (pointer.x - pointer.smoothX) * 0.12
        pointer.smoothY += (pointer.y - pointer.smoothY) * 0.12
      } else {
        pointer.smoothX += (width * 0.5 - pointer.smoothX) * 0.06
        pointer.smoothY += (height * 0.5 - pointer.smoothY) * 0.06
      }

      ctx.clearRect(0, 0, width, height)
      const { left, right } = buildConduits(timeSec)

      drawRibbonSide(
        left,
        LEFT_GATES,
        timeSec,
        isDark ? "#d97757" : "#b64b2b",
        0.11,
        true
      )
      drawRibbonSide(
        right,
        RIGHT_GATES,
        timeSec,
        isDark ? "#4cc38a" : "#16a34a",
        0.095,
        false
      )
    }

    const loop = (now: number) => {
      if (visible && !prefersReduced) {
        renderFrame(now)
      }
      if (!prefersReduced) {
        rafId = requestAnimationFrame(loop)
      }
    }

    const observer = new IntersectionObserver(
      ([entry]) => {
        visible = entry.isIntersecting
      },
      { threshold: 0.02 }
    )
    observer.observe(canvas)

    resize()
    renderFrame(startTime)

    window.addEventListener("resize", resize)
    window.addEventListener("pointermove", onPointerMove, { passive: true })
    window.addEventListener("pointerleave", onPointerLeave)

    if (!prefersReduced) {
      rafId = requestAnimationFrame(loop)
    }

    return () => {
      cancelAnimationFrame(rafId)
      observer.disconnect()
      window.removeEventListener("resize", resize)
      window.removeEventListener("pointermove", onPointerMove)
      window.removeEventListener("pointerleave", onPointerLeave)
    }
  }, [mounted, resolvedTheme, prefersReduced])

  return (
    <canvas
      ref={canvasRef}
      aria-hidden="true"
      className="pointer-events-none absolute inset-0 size-full select-none opacity-30 sm:opacity-90 md:opacity-100"
    />
  )
}
