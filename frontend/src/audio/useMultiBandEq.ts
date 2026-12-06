import { useEffect, useRef } from "react";
import { MultiBandEqEngine } from "./MultiBandEqEngine";

export function useMultiBandEq(): MultiBandEqEngine {
  const ref = useRef<MultiBandEqEngine | null>(null);
  ref.current ??= new MultiBandEqEngine();

  useEffect(() => {
    const current = ref.current;
    return () => current?.dispose();
  }, []);

  return ref.current;
}
