import { useCallback, useRef, useState } from "react";
import { Refused } from "../api/client";

/** Runs changes one after another, and keeps what went wrong with the last one. */
export function useSaving() {
  const [waiting, setWaiting] = useState(0);
  const [problem, setProblem] = useState<string>();
  const last = useRef(Promise.resolve());

  const save = useCallback((change: () => Promise<void>) => {
    setWaiting((count) => count + 1);
    last.current = last.current.then(async () => {
      setProblem(undefined);
      try {
        await change();
      } catch (error) {
        setProblem(
          error instanceof Refused
            ? error.message
            : "This did not work. Check that the app is still running, then try again.",
        );
      }
      setWaiting((count) => count - 1);
    });
    return last.current;
  }, []);

  return { busy: waiting > 0, problem, save };
}
