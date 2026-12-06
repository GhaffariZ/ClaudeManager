"use client"

import * as React from "react"
import { detectClientOs, type OsKey } from "@/lib/data"

const noopSubscribe = () => () => {}

export function useIsClient(): boolean {
  return React.useSyncExternalStore(
    noopSubscribe,
    () => true,
    () => false
  )
}

export function useDetectedOs(): OsKey {
  return React.useSyncExternalStore(
    noopSubscribe,
    detectClientOs,
    () => "windows"
  )
}
