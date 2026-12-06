import { useEffect, useRef } from "react";
import { ClientDspPlayer } from "./ClientDspPlayer";

export function useClientDspPlayer(): ClientDspPlayer {
  const player = useRef<ClientDspPlayer | null>(null);
  player.current ??= new ClientDspPlayer();

  useEffect(() => {
    const current = player.current;
    return () => current?.dispose();
  }, []);

  return player.current;
}
