import { useEffect, useRef } from "react";
import { DualTrackAbPlayer } from "./DualTrackAbPlayer";

export function useDualTrackAb(): DualTrackAbPlayer {
  const player = useRef<DualTrackAbPlayer | null>(null);
  player.current ??= new DualTrackAbPlayer();

  useEffect(() => {
    const current = player.current;
    return () => current?.dispose();
  }, []);

  return player.current;
}
