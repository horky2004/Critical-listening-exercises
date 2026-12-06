import { useEffect, useRef } from "react";
import { CompressorWorkletEngine } from "./CompressorWorkletEngine";

export function useCompressorWorklet(): CompressorWorkletEngine {
  const ref = useRef<CompressorWorkletEngine | null>(null);
  ref.current ??= new CompressorWorkletEngine();

  useEffect(() => {
    const current = ref.current;
    return () => current?.dispose();
  }, []);

  return ref.current;
}
