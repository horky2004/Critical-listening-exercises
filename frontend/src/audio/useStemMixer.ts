import { useEffect, useRef } from "react";
import { StemMixerEngine } from "./StemMixerEngine";

export function useStemMixer(): StemMixerEngine {
  const ref = useRef<StemMixerEngine | null>(null);
  ref.current ??= new StemMixerEngine();

  useEffect(() => {
    const current = ref.current;
    return () => current?.dispose();
  }, []);

  return ref.current;
}
