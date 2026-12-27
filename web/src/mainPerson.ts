import { useCallback, useEffect, useState } from "react";

const PARAMETER = "main";
const STORED = "handshakes.main";

const fromAddress = () => new URLSearchParams(window.location.search).get(PARAMETER) ?? undefined;

function addressFor(id: string | undefined) {
  const address = new URL(window.location.href);
  if (id === undefined) {
    address.searchParams.delete(PARAMETER);
  } else {
    address.searchParams.set(PARAMETER, id);
  }
  return address;
}

/**
 * The chosen main person. The choice is in the page address, so every tab has its own and the Back button works.
 * The last one is also remembered in the browser for the next start.
 */
export function useMainPersonId() {
  const [id, setId] = useState(() => fromAddress() ?? window.localStorage.getItem(STORED) ?? undefined);

  useEffect(() => {
    const onBack = () => setId(fromAddress());
    window.addEventListener("popstate", onBack);
    return () => window.removeEventListener("popstate", onBack);
  }, []);

  const choose = useCallback((next: string) => {
    window.history.pushState(null, "", addressFor(next));
    setId(next);
  }, []);

  /** Call this with the main person that the server really used. */
  const confirm = useCallback((used: string) => {
    window.history.replaceState(null, "", addressFor(used));
    window.localStorage.setItem(STORED, used);
    // From now on this person stays the main one, also when an edit gives somebody else the most links.
    setId(used);
  }, []);

  /** Lets the server choose, because the current ID does not exist. */
  const forget = useCallback(() => {
    window.history.replaceState(null, "", addressFor(undefined));
    window.localStorage.removeItem(STORED);
    setId(undefined);
  }, []);

  return { id, choose, confirm, forget };
}
