"use client"

import * as React from "react"
import {
  motion,
  useScroll,
  useSpring,
  useReducedMotion,
  type HTMLMotionProps,
} from "motion/react"

export const UNSLOP_EASE = [0.22, 1, 0.36, 1] as const

export function ScrollProgressBar() {
  const { scrollYProgress } = useScroll()
  const scaleX = useSpring(scrollYProgress, {
    stiffness: 280,
    damping: 34,
    restDelta: 0.001,
  })
  const prefersReduced = useReducedMotion()

  if (prefersReduced) {
    return null
  }

  return (
    <motion.div
      aria-hidden="true"
      className="pointer-events-none absolute inset-x-0 bottom-0 h-[1.5px] origin-left bg-[var(--cm-accent)]"
      style={{ scaleX }}
    />
  )
}

interface RevealProps extends HTMLMotionProps<"div"> {
  delay?: number
  y?: number
}

export function Reveal({
  children,
  delay = 0,
  y = 10,
  className,
  ...props
}: RevealProps) {
  return (
    <motion.div
      initial={{ opacity: 0.92, y }}
      whileInView={{ opacity: 1, y: 0 }}
      viewport={{ once: true, amount: "some" }}
      transition={{
        duration: 0.38,
        delay,
        ease: UNSLOP_EASE,
      }}
      className={className}
      {...props}
    >
      {children}
    </motion.div>
  )
}

export function StaggerGroup({
  children,
  className,
}: {
  children: React.ReactNode
  className?: string
}) {
  return (
    <motion.div
      initial="hidden"
      whileInView="visible"
      viewport={{ once: true, amount: "some" }}
      variants={{
        hidden: {},
        visible: {
          transition: {
            staggerChildren: 0.05,
          },
        },
      }}
      className={className}
    >
      {children}
    </motion.div>
  )
}

export function StaggerItem({
  children,
  className,
}: {
  children: React.ReactNode
  className?: string
}) {
  return (
    <motion.div
      variants={{
        hidden: { opacity: 0.92, y: 10 },
        visible: {
          opacity: 1,
          y: 0,
          transition: { duration: 0.35, ease: UNSLOP_EASE },
        },
      }}
      className={className}
    >
      {children}
    </motion.div>
  )
}
